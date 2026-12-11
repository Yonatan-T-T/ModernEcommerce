/**
 * Telegram Mini App support.
 *
 * Nothing here runs for normal website visitors: the Telegram SDK is only downloaded when the
 * page was launched from Telegram, which Telegram signals with `tgWebAppData` in the URL hash.
 * See https://core.telegram.org/bots/webapps
 */

export interface TelegramBottomButton {
  setText(text: string): TelegramBottomButton;
  show(): TelegramBottomButton;
  hide(): TelegramBottomButton;
  onClick(callback: () => void): TelegramBottomButton;
  offClick(callback: () => void): TelegramBottomButton;
  setParams(params: { text?: string; color?: string; text_color?: string; is_active?: boolean; is_visible?: boolean }): TelegramBottomButton;
}

export interface TelegramBackButton {
  show(): TelegramBackButton;
  hide(): TelegramBackButton;
  onClick(callback: () => void): TelegramBackButton;
  offClick(callback: () => void): TelegramBackButton;
}

export interface TelegramWebApp {
  initData: string;
  version: string;
  platform: string;
  colorScheme: 'light' | 'dark';
  themeParams: Record<string, string | undefined>;
  ready(): void;
  expand(): void;
  isVersionAtLeast(version: string): boolean;
  setHeaderColor(color: string): void;
  setBackgroundColor(color: string): void;
  openLink(url: string): void;
  onEvent(event: string, callback: () => void): void;
  offEvent(event: string, callback: () => void): void;
  MainButton: TelegramBottomButton;
  BackButton: TelegramBackButton;
  HapticFeedback?: { impactOccurred(style: 'light' | 'medium' | 'heavy' | 'rigid' | 'soft'): void };
}

declare global {
  interface Window {
    Telegram?: { WebApp?: TelegramWebApp };
  }
}

const SDK_URL = 'https://telegram.org/js/telegram-web-app.js';
const SESSION_FLAG = 'lumina_telegram_launch';

/** True when this tab was opened as a Telegram Mini App (also after in-app navigation or reload). */
export function isTelegramLaunch(): boolean {
  try {
    if (window.location.hash.includes('tgWebAppData=')) {
      sessionStorage.setItem(SESSION_FLAG, '1');
      return true;
    }
    return sessionStorage.getItem(SESSION_FLAG) === '1';
  } catch {
    return false;
  }
}

let sdkPromise: Promise<TelegramWebApp | null> | null = null;

/** Loads Telegram's SDK once. Resolves to null outside Telegram or if the script can't load. */
export function loadTelegramWebApp(): Promise<TelegramWebApp | null> {
  if (sdkPromise) return sdkPromise;

  if (!isTelegramLaunch()) {
    sdkPromise = Promise.resolve(null);
    return sdkPromise;
  }

  sdkPromise = new Promise((resolve) => {
    if (window.Telegram?.WebApp) {
      resolve(window.Telegram.WebApp);
      return;
    }
    const script = document.createElement('script');
    script.src = SDK_URL;
    script.async = true;
    script.onload = () => {
      const webApp = window.Telegram?.WebApp;
      // Opened with a stale session flag but not inside Telegram: behave like the normal site.
      resolve(webApp && webApp.initData ? webApp : null);
    };
    script.onerror = () => resolve(null);
    document.head.appendChild(script);
  });

  return sdkPromise;
}

/** Accounts created through Telegram get a placeholder address the server never mails (see TelegramAuthService). */
const TELEGRAM_PLACEHOLDER_EMAIL = /@telegram\.luminabeauty\.invalid$/i;

export function isTelegramPlaceholderEmail(email?: string | null): boolean {
  return !!email && TELEGRAM_PLACEHOLDER_EMAIL.test(email);
}

/** What to show for a customer's email: Telegram accounts read "Telegram account". */
export function displayEmail(email?: string | null): string {
  return isTelegramPlaceholderEmail(email) ? 'Telegram account' : email ?? '';
}

/** A real contact address for forms, or empty so a Telegram customer types one. */
export function contactEmail(email?: string | null): string {
  return isTelegramPlaceholderEmail(email) ? '' : email ?? '';
}
