/// <reference types="vite/client" />

interface ImportMetaEnv {
  /** "true" shows the one-click demo logins in a production build (public demo only). */
  readonly VITE_SHOW_DEMO_LOGINS?: string;
}

interface ImportMeta {
  readonly env: ImportMetaEnv;
}
