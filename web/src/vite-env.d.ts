/// <reference types="vite/client" />
/// <reference types="vite-plugin-pwa/client" />

interface ImportMetaEnv {
  readonly VITE_API_URL?: string
  readonly VITE_USE_MOCK_API?: string
  readonly VITE_DEMO_USER?: string
  readonly VITE_DEMO_PASSWORD?: string
}
