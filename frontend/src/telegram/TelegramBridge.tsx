import { useEffect, useRef, useState } from 'react';
import { useDispatch, useSelector } from 'react-redux';
import { useLocation, useNavigate } from 'react-router-dom';
import api from '@/api/client';
import { RootState } from '@/store/store';
import { setCredentials } from '@/store/slices/authSlice';
import { setTheme } from '@/store/slices/themeAndConfigSlices';
import { useTranslation } from '@/i18n/translations';
import { loadTelegramWebApp, type TelegramWebApp } from './telegram';

const BRAND_ROSE_GOLD = '#B76E79';
const LIGHT_BACKGROUND = '#FDFBF7'; // lumina-50
const DARK_BACKGROUND = '#0F0F11'; // charcoal-900

/**
 * Connects the store to Telegram when it runs as a Mini App: Telegram look, back button,
 * a Checkout main button on the cart, and sign-in with the customer's Telegram account.
 * Renders nothing and does nothing on the normal website.
 */
export const TelegramBridge = () => {
  const [webApp, setWebApp] = useState<TelegramWebApp | null>(null);
  const dispatch = useDispatch();
  const navigate = useNavigate();
  const location = useLocation();
  const { t } = useTranslation();
  const isAuthenticated = useSelector((state: RootState) => state.auth.isAuthenticated);
  const isDarkMode = useSelector((state: RootState) => state.theme.isDarkMode);
  const cartCount = useSelector((state: RootState) => state.cart.items.length);
  const signInAttempted = useRef(false);

  // 1. Load Telegram's SDK only when launched from Telegram, then tell Telegram we're ready.
  useEffect(() => {
    let cancelled = false;
    loadTelegramWebApp().then((app) => {
      if (cancelled || !app) return;
      document.documentElement.classList.add('telegram-mini-app');

      // Follow Telegram's light/dark mode unless the customer already picked one in the store.
      let savedTheme: string | null = null;
      try {
        savedTheme = localStorage.getItem('lumina_theme');
      } catch {
        /* storage unavailable */
      }
      if (!savedTheme) dispatch(setTheme(app.colorScheme === 'dark'));

      app.ready();
      app.expand();
      setWebApp(app);
    });
    return () => {
      cancelled = true;
    };
  }, [dispatch]);

  // 2. Match Telegram's header and background to the store's theme.
  useEffect(() => {
    if (!webApp) return;
    const background = isDarkMode ? DARK_BACKGROUND : LIGHT_BACKGROUND;
    try {
      if (webApp.isVersionAtLeast('6.1')) webApp.setBackgroundColor(background);
      if (webApp.isVersionAtLeast('6.9')) webApp.setHeaderColor(background);
    } catch {
      /* older Telegram clients ignore colours */
    }
  }, [webApp, isDarkMode]);

  // 3. Sign in with the Telegram account (the server checks Telegram's signature).
  useEffect(() => {
    if (!webApp || isAuthenticated || signInAttempted.current || !webApp.initData) return;
    signInAttempted.current = true;
    api
      .post('/auth/telegram', { initData: webApp.initData })
      .then(({ data }) => {
        if (data?.succeeded && data.data?.token && data.data?.user) {
          dispatch(setCredentials({ user: data.data.user, token: data.data.token }));
        }
      })
      .catch(() => {
        // Stay a guest: browsing, cart and email sign-in all still work.
      });
  }, [webApp, isAuthenticated, dispatch]);

  // 4. Telegram's back button replaces the browser's on inner pages.
  useEffect(() => {
    if (!webApp || !webApp.isVersionAtLeast('6.1')) return;
    const goBack = () => navigate(-1);
    if (location.pathname === '/') {
      webApp.BackButton.hide();
      return;
    }
    webApp.BackButton.onClick(goBack);
    webApp.BackButton.show();
    return () => {
      webApp.BackButton.offClick(goBack);
    };
  }, [webApp, location.pathname, navigate]);

  // 5. A Checkout button at the bottom of Telegram while on the cart.
  useEffect(() => {
    if (!webApp) return;
    const button = webApp.MainButton;
    if (location.pathname !== '/cart' || cartCount === 0) {
      button.hide();
      return;
    }
    const goToCheckout = () => {
      webApp.HapticFeedback?.impactOccurred('light');
      navigate('/checkout');
    };
    button.setParams({ text: t('cart.checkout'), color: BRAND_ROSE_GOLD, text_color: '#FFFFFF', is_active: true });
    button.onClick(goToCheckout);
    button.show();
    return () => {
      button.offClick(goToCheckout);
    };
  }, [webApp, location.pathname, cartCount, navigate, t]);

  return null;
};
