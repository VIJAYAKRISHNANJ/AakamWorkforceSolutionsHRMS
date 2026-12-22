using Aakam.Hrms.Api.Data;
using Aakam.Hrms.Api.Domain;
using Aakam.Hrms.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace Aakam.Hrms.Api.Endpoints;

public record EmployeeDocumentDto(Guid Id, string Category, string FileName, string ContentType, long SizeBytes, string? Note,
    DateTime UploadedAtUtc, string? UploadedByName);

/// <summary>
/// Documents on an employee's record (FR-EMP-006): HR and the employee themself can view and upload;
/// only HR (employees.manage) can delete. PDF, JPEG, PNG and WebP up to 5 MB, checked by content, not by name.
/// </summary>
public static class EmployeeDocumentEndpoints
{
    public const long MaxBytes = 5 * 1024 * 1024;

    public static RouteGroupBuilder MapEmployeeDocumentEndpoints(this RouteGroupBuilder group)
    {
        var g = group.MapGroup("/employees").WithTags("Employee documents");
        g.MapGet("/document-categories", () => Results.Ok(DocumentCategories.All)).RequireAuthorization();
        g.MapGet("/{id:guid}/documents", List).RequireAuthorization();
        // Signed-in calls carry a bearer token, not cookies, so form posts need no antiforgery token
        g.MapPost("/{id:guid}/documents", Upload).RequireAuthorization().DisableAntiforgery();
        g.MapGet("/documents/{docId:guid}/file", Download).RequireAuthorization();
        g.MapDelete("/documents/{docId:guid}", Delete).RequireAuthorization(Permissions.EmployeesManage);
        return group;
    }

    private static async Task<IResult> List(Guid id, AppDbContext db, CurrentUser me)
    {
        var e = await db.Employees.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == me.TenantId);
        if (e is null || !EmployeeEndpoints.CanView(e, me)) return NotFound("That employee does not exist.");
        var docs = await (from d in db.EmployeeDocuments
                          where d.EmployeeId == id
                          join u in db.Users on d.UploadedBy equals u.Id into up
                          from u in up.DefaultIfEmpty()
                          orderby d.UploadedAtUtc descending
                          select new EmployeeDocumentDto(d.Id, d.Category, d.FileName, d.ContentType, d.SizeBytes, d.Note,
                              d.UploadedAtUtc, u == null ? null : u.FullName)).ToListAsync();
        return Results.Ok(docs);
    }

    private static async Task<IResult> Upload(Guid id, IFormFile? file, [Microsoft.AspNetCore.Mvc.FromForm] string? category,
        [Microsoft.AspNetCore.Mvc.FromForm] string? note, AppDbContext db, CurrentUser me, AuditService audit)
    {
        var e = await db.Employees.FirstOrDefaultAsync(x => x.Id == id && x.TenantId == me.TenantId);
        if (e is null || !EmployeeEndpoints.CanView(e, me)) return NotFound("That employee does not exist.");
        var isSelf = e.UserId == me.Id;
        if (!isSelf && !me.Has(Permissions.EmployeesManage))
            return Results.Problem(statusCode: 403, title: "Not allowed", detail: "Only HR can add documents to someone else's record.");

        if (file is null || file.Length == 0) return Bad("Choose a file to upload.");
        if (file.Length > MaxBytes) return Bad("The file must be 5 MB or smaller.");
        var cat = DocumentCategories.All.FirstOrDefault(c => c.Equals(category?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (cat is null) return Bad($"Choose a category: {string.Join(", ", DocumentCategories.All)}.");
        var cleanNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (cleanNote?.Length > 300) return Bad("The note can be at most 300 characters.");

        byte[] data;
        using (var ms = new MemoryStream())
        {
            await file.CopyToAsync(ms);
            data = ms.ToArray();
        }
        var type = Sniff(data);
        if (type is null) return Bad("Only PDF, JPEG, PNG or WebP files can be uploaded.");

        var doc = new EmployeeDocument
        {
            TenantId = me.TenantId, EmployeeId = e.Id, Category = cat, FileName = SafeName(file.FileName, type),
            ContentType = type, SizeBytes = data.Length, Note = cleanNote, UploadedBy = me.Id,
        };
        db.EmployeeDocuments.Add(doc);
        db.EmployeeDocumentContents.Add(new EmployeeDocumentContent { DocumentId = doc.Id, Data = data });
        audit.Record("employee.document_upload", null, "employee", e.Id.ToString(),
            new { document = doc.Id, doc.Category, doc.FileName, doc.SizeBytes }, me.TenantId);
        await db.SaveChangesAsync();
        var uploader = await db.Users.Where(u => u.Id == me.Id).Select(u => u.FullName).FirstOrDefaultAsync();
        return Results.Ok(new EmployeeDocumentDto(doc.Id, doc.Category, doc.FileName, doc.ContentType, doc.SizeBytes, doc.Note,
            doc.UploadedAtUtc, uploader));
    }

    private static async Task<IResult> Download(Guid docId, bool? download, AppDbContext db, CurrentUser me, HttpContext http)
    {
        var doc = await db.EmployeeDocuments.FirstOrDefaultAsync(d => d.Id == docId && d.TenantId == me.TenantId);
        if (doc is null) return NotFound("That document does not exist.");
        var e = await db.Employees.FirstAsync(x => x.Id == doc.EmployeeId);
        if (!EmployeeEndpoints.CanView(e, me)) return NotFound("That document does not exist.");

        var content = await db.EmployeeDocumentContents.Where(c => c.DocumentId == docId).Select(c => c.Data).FirstAsync();
        http.Response.Headers.CacheControl = "private, no-store";
        http.Response.Headers["X-Content-Type-Options"] = "nosniff";
        return download == true
            ? Results.File(content, doc.ContentType, doc.FileName)
            : Results.File(content, doc.ContentType); // inline, for preview
    }

    private static async Task<IResult> Delete(Guid docId, AppDbContext db, CurrentUser me, AuditService audit)
    {
        var doc = await db.EmployeeDocuments.FirstOrDefaultAsync(d => d.Id == docId && d.TenantId == me.TenantId);
        if (doc is null) return NotFound("That document does not exist.");
        db.EmployeeDocuments.Remove(doc); // its content goes with it (cascade)
        audit.Record("employee.document_delete", null, "employee", doc.EmployeeId.ToString(),
            new { document = doc.Id, doc.Category, doc.FileName }, me.TenantId);
        await db.SaveChangesAsync();
        return Results.NoContent();
    }

    /// <summary>The real file type from its first bytes, or null if it is not an allowed type.</summary>
    internal static string? Sniff(byte[] d)
    {
        bool Starts(params byte[] sig) => d.Length >= sig.Length && d.AsSpan(0, sig.Length).SequenceEqual(sig);
        if (Starts(0x25, 0x50, 0x44, 0x46, 0x2D)) return "application/pdf"; // %PDF-
        if (Starts(0xFF, 0xD8, 0xFF)) return "image/jpeg";
        if (Starts(0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A)) return "image/png";
        if (d.Length >= 12 && Starts(0x52, 0x49, 0x46, 0x46) && d.AsSpan(8, 4).SequenceEqual("WEBP"u8)) return "image/webp";
        return null;
    }

    /// <summary>The uploaded name without folders or odd characters, with an extension that matches its real type.</summary>
    private static string SafeName(string name, string type)
    {
        var baseName = Path.GetFileNameWithoutExtension(Path.GetFileName(name ?? ""));
        baseName = new string(baseName.Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' or '.' or '(' or ')').ToArray()).Trim();
        if (baseName.Length == 0) baseName = "document";
        if (baseName.Length > 150) baseName = baseName[..150];
        var ext = type switch { "application/pdf" => ".pdf", "image/jpeg" => ".jpg", "image/png" => ".png", _ => ".webp" };
        return baseName + ext;
    }

    private static IResult Bad(string detail) => Results.Problem(statusCode: 400, title: "Check the details", detail: detail);
    private static IResult NotFound(string detail) => Results.Problem(statusCode: 404, title: "Not found", detail: detail);
}
