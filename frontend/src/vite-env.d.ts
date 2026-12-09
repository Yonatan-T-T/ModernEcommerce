/// <reference types="vite/client" />

interface ImportMetaEnv {
  /** "true" shows the one-click demo logins in a production build (public demo only). */
  readonly VITE_SHOW_DEMO_LOGINS?: string;
  /**
   * Backend address when it runs on another domain, e.g. https://lumina-api.azurewebsites.net
   * (no trailing slash, no /api). Leave unset in development: Vite proxies /api to localhost:5000.
   */
  readonly VITE_API_BASE_URL?: string;
}

interface ImportMeta {
  readonly env: ImportMetaEnv;
}
