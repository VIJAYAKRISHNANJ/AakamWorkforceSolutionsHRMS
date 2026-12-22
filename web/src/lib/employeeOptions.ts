// Choices and helpers shared by the employee pages (they match the API's EmployeeRules)

export const GENDERS = ['Male', 'Female', 'Other']
export const MARITAL = ['Single', 'Married', 'Divorced', 'Widowed']
export const BLOOD_GROUPS = ['A+', 'A-', 'B+', 'B-', 'AB+', 'AB-', 'O+', 'O-']

/** "Priya Raman" → "PR" */
export function initials(name: string) {
  return name
    .split(/\s+/)
    .filter(Boolean)
    .slice(0, 2)
    .map((p) => p[0]!.toUpperCase())
    .join('')
}
