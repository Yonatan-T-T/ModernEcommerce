import React, { Suspense, lazy, useEffect, useState } from "react";
import { useTranslation } from "@/i18n/translations";
import { Routes, Route, useLocation } from "react-router-dom";
import { useIsMutating } from "@tanstack/react-query";
import { useDispatch, useSelector } from "react-redux";
import { RootState } from "@/store/store";
import { logout } from "@/store/slices/authSlice";
import { showToast } from "@/store/slices/toastSlice";
import { setConfig } from "@/store/slices/themeAndConfigSlices";
import { setCartItems } from "@/store/slices/cartSlice";
import { setWishlist } from "@/store/slices/wishlistSlice";
import {
  fetchStoreConfig,
  fetchUserCart,
  syncUserCartApi,
  fetchWishlistIds,
  toggleWishlistApi,
} from "@/api/queries";

// Common Components
import { Navbar } from "@/components/common/Navbar";
import { Footer } from "@/components/common/Footer";
import { CartDrawer } from "@/components/common/CartDrawer";
import { AuthModal } from "@/components/common/AuthModal";
import { MobileBottomNav } from "@/components/common/MobileBottomNav";
import { ToastContainer } from "@/components/common/ToastContainer";
import { AiConciergeDrawer } from "@/components/skin-ai/AiConciergeDrawer";
import { TelegramBridge } from "@/telegram/TelegramBridge";

// Storefront Pages (HomePage eager for fast LCP; secondary routes lazy-loaded)
import { HomePage } from "@/pages/HomePage";
const CatalogPage = lazy(() =>
  import("@/pages/CatalogPage").then((m) => ({ default: m.CatalogPage })),
);
const ProductDetailPage = lazy(() =>
  import("@/pages/ProductDetailPage").then((m) => ({
    default: m.ProductDetailPage,
  })),
);
const CartPage = lazy(() =>
  import("@/pages/CartPage").then((m) => ({ default: m.CartPage })),
);
const CheckoutPage = lazy(() =>
  import("@/pages/CheckoutPage").then((m) => ({ default: m.CheckoutPage })),
);
const OrderConfirmationPage = lazy(() =>
  import("@/pages/OrderConfirmationPage").then((m) => ({
    default: m.OrderConfirmationPage,
  })),
);
const OrderTrackingPage = lazy(() =>
  import("@/pages/OrderTrackingPage").then((m) => ({
    default: m.OrderTrackingPage,
  })),
);
const AccountPage = lazy(() =>
  import("@/pages/AccountPage").then((m) => ({ default: m.AccountPage })),
);
const WishlistPage = lazy(() =>
  import("@/pages/WishlistPage").then((m) => ({ default: m.WishlistPage })),
);
const SkinAiPage = lazy(() =>
  import("@/pages/SkinAiPage").then((m) => ({ default: m.SkinAiPage })),
);
const NotFoundPage = lazy(() =>
  import("@/pages/NotFoundPage").then((m) => ({ default: m.NotFoundPage })),
);

// Admin Pages (lazy-loaded into separate chunks)
const AdminLayout = lazy(() =>
  import("@/components/admin/AdminLayout").then((m) => ({
    default: m.AdminLayout,
  })),
);
const AdminDashboardPage = lazy(() =>
  import("@/pages/admin/AdminDashboardPage").then((m) => ({
    default: m.AdminDashboardPage,
  })),
);
const AdminProductsPage = lazy(() =>
  import("@/pages/admin/AdminProductsPage").then((m) => ({
    default: m.AdminProductsPage,
  })),
);
const AdminInventoryPage = lazy(() =>
  import("@/pages/admin/AdminInventoryPage").then((m) => ({
    default: m.AdminInventoryPage,
  })),
);
const AdminOrdersPage = lazy(() =>
  import("@/pages/admin/AdminOrdersPage").then((m) => ({
    default: m.AdminOrdersPage,
  })),
);
const AdminCategoriesBrandsPage = lazy(() =>
  import("@/pages/admin/AdminCategoriesBrandsPage").then((m) => ({
    default: m.AdminCategoriesBrandsPage,
  })),
);
const AdminCouponsPage = lazy(() =>
  import("@/pages/admin/AdminCouponsAndCustomersPages").then((m) => ({
    default: m.AdminCouponsPage,
  })),
);
const AdminCustomersPage = lazy(() =>
  import("@/pages/admin/AdminCouponsAndCustomersPages").then((m) => ({
    default: m.AdminCustomersPage,
  })),
);

// Sales Console Pages
const SalesLayout = lazy(() =>
  import("@/components/sales/SalesLayout").then((m) => ({
    default: m.SalesLayout,
  })),
);
const SalesPosPage = lazy(() =>
  import("@/pages/sales/SalesPosPage").then((m) => ({
    default: m.SalesPosPage,
  })),
);
const SalesVerificationsPage = lazy(() =>
  import("@/pages/sales/SalesVerificationsPage").then((m) => ({
    default: m.SalesVerificationsPage,
  })),
);

const RouteFallback: React.FC = () => (
  <div className="min-h-[50vh] flex items-center justify-center">
    <div className="w-8 h-8 rounded-full border-2 border-roseGold border-t-transparent animate-spin" />
  </div>
);

export const App: React.FC = () => {
  const dispatch = useDispatch();
  const location = useLocation();
  const { isDarkMode } = useSelector((state: RootState) => state.theme);
  const { language } = useSelector((state: RootState) => state.language);
  const { t } = useTranslation();
  const { isAuthenticated, user } = useSelector(
    (state: RootState) => state.auth,
  );
  const isAdminRoute =
    location.pathname.startsWith("/admin") ||
    location.pathname.startsWith("/sales");
  const [isAiDrawerOpen, setIsAiDrawerOpen] = useState(false);
  const [isOffline, setIsOffline] = useState(!navigator.onLine);
  const isMutating = useIsMutating();

  // Warn before closing tab if a save/payment request is currently in flight
  useEffect(() => {
    if (isMutating === 0) return;
    const handleBeforeUnload = (e: BeforeUnloadEvent) => {
      e.preventDefault();
      e.returnValue = "";
    };
    window.addEventListener("beforeunload", handleBeforeUnload);
    return () => window.removeEventListener("beforeunload", handleBeforeUnload);
  }, [isMutating]);

  // Monitor online/offline state & slow network errors
  useEffect(() => {
    const handleOffline = () => setIsOffline(true);
    const handleOnline = () => {
      setIsOffline(false);
      dispatch(showToast({ message: "Back online.", type: "success" }));
    };
    let lastNetworkToast = 0;
    const handleNetworkError = (e: Event) => {
      const now = Date.now();
      if (now - lastNetworkToast < 5000) return;
      lastNetworkToast = now;
      const msg = (e as CustomEvent<string>).detail || "Connection issue. Please try again.";
      dispatch(showToast({ message: msg, type: "error" }));
    };

    window.addEventListener("offline", handleOffline);
    window.addEventListener("online", handleOnline);
    window.addEventListener("lumina-network-error", handleNetworkError);
    return () => {
      window.removeEventListener("offline", handleOffline);
      window.removeEventListener("online", handleOnline);
      window.removeEventListener("lumina-network-error", handleNetworkError);
    };
  }, [dispatch]);

  useEffect(() => {
    const handleOpenAi = () => setIsAiDrawerOpen(true);
    const handleAuthExpired = () => {
      dispatch(logout());
      dispatch(
        showToast({
          message: "Your session has expired. Please sign in again.",
          type: "info",
        }),
      );
    };
    window.addEventListener("open-lumina-ai", handleOpenAi);
    window.addEventListener("lumina-auth-expired", handleAuthExpired);
    return () => {
      window.removeEventListener("open-lumina-ai", handleOpenAi);
      window.removeEventListener("lumina-auth-expired", handleAuthExpired);
    };
  }, [dispatch]);

  // Keep <html lang> in sync so screen readers pronounce Amharic correctly and :lang(am) styles apply
  useEffect(() => {
    document.documentElement.lang = language;
  }, [language]);

  // Synchronize dark mode class on documentElement
  useEffect(() => {
    if (isDarkMode) {
      document.documentElement.classList.add("dark");
    } else {
      document.documentElement.classList.remove("dark");
    }
  }, [isDarkMode]);

  // Load backend store configuration (configurable store name, currency, free shipping threshold)
  useEffect(() => {
    fetchStoreConfig()
      .then((cfg) => dispatch(setConfig(cfg)))
      .catch(() => {});
  }, [dispatch]);

  // Sync cart & wishlist with the logged-in user's backend profile
  useEffect(() => {
    if (!isAuthenticated || !user?.id) return;

    let cancelled = false;

    const syncUserData = async () => {
      // 1. Sync Cart (merge any guest items added before sign-in with server cart)
      try {
        const localRawCart = localStorage.getItem("lumina_cart");
        const localCart = localRawCart ? JSON.parse(localRawCart) : [];
        const serverCart = await fetchUserCart();

        if (!cancelled) {
          if (localCart.length > 0) {
            const mergedMap = new Map<
              string,
              { productId: number; productVariantId?: number; quantity: number }
            >();
            for (const item of serverCart) {
              mergedMap.set(`${item.productId}-${item.productVariantId || 0}`, {
                productId: item.productId,
                productVariantId: item.productVariantId,
                quantity: item.quantity,
              });
            }
            for (const item of localCart) {
              const key = `${item.productId}-${item.productVariantId || 0}`;
              const existing = mergedMap.get(key);
              if (existing) {
                existing.quantity = Math.max(existing.quantity, item.quantity);
              } else {
                mergedMap.set(key, {
                  productId: item.productId,
                  productVariantId: item.productVariantId,
                  quantity: item.quantity,
                });
              }
            }
            const syncedCart = await syncUserCartApi(
              Array.from(mergedMap.values()),
            );
            if (!cancelled) dispatch(setCartItems(syncedCart));
          } else {
            dispatch(setCartItems(serverCart));
          }
        }
      } catch {
        // Keep local cart if cart endpoint is unavailable
      }

      // 2. Sync Wishlist
      try {
        const localRawWishlist = localStorage.getItem("lumina_wishlist");
        const localWishlist: number[] = localRawWishlist
          ? JSON.parse(localRawWishlist)
          : [];
        const serverWishlist = await fetchWishlistIds();

        if (!cancelled) {
          const missingOnServer = localWishlist.filter(
            (id) => !serverWishlist.includes(id),
          );
          for (const id of missingOnServer) {
            await toggleWishlistApi(id);
          }
          const finalWishlist =
            missingOnServer.length > 0
              ? await fetchWishlistIds()
              : serverWishlist;
          if (!cancelled) dispatch(setWishlist(finalWishlist));
        }
      } catch {
        // Keep local wishlist if wishlist endpoint is unavailable
      }
    };

    syncUserData();
    return () => {
      cancelled = true;
    };
  }, [isAuthenticated, user?.id, dispatch]);

  // Scroll to top on navigation
  useEffect(() => {
    window.scrollTo(0, 0);
  }, [location.pathname]);

  return (
    <div className="min-h-[100dvh] flex flex-col bg-lumina-50 dark:bg-charcoal-900 text-charcoal-900 dark:text-lumina-100 transition-colors">
      <a
        href="#main-content"
        className="sr-only focus:not-sr-only focus:fixed focus:top-2 focus:left-2 focus:z-[100] focus:px-4 focus:py-2 focus:rounded-xl focus:bg-roseGold focus:text-white focus:text-xs focus:font-bold focus:shadow-lg"
      >
        {t('common.skipToContent')}
      </a>
      {isOffline && (
        <div
          role="status"
          className="bg-amber-500 text-white text-center text-xs font-semibold py-2 px-4 z-50"
        >
          You are offline or on an unstable connection. Some features may be unavailable until you reconnect.
        </div>
      )}
      {!isAdminRoute && <Navbar />}

      <main id="main-content" tabIndex={-1} className="flex-1 focus:outline-none">
        <Suspense fallback={<RouteFallback />}>
          <Routes>
            {/* Customer Storefront */}
            <Route path="/" element={<HomePage />} />
            <Route path="/shop" element={<CatalogPage />} />
            <Route path="/product/:slug" element={<ProductDetailPage />} />
            <Route path="/cart" element={<CartPage />} />
            <Route path="/checkout" element={<CheckoutPage />} />
            <Route
              path="/order-confirmation/:orderNumber"
              element={<OrderConfirmationPage />}
            />
            <Route path="/order-tracking" element={<OrderTrackingPage />} />
            <Route
              path="/order-tracking/:orderNumber"
              element={<OrderTrackingPage />}
            />
            <Route path="/account" element={<AccountPage />} />
            <Route path="/wishlist" element={<WishlistPage />} />
            <Route path="/skin-ai" element={<SkinAiPage />} />

            {/* Admin Console */}
            <Route path="/admin" element={<AdminLayout />}>
              <Route index element={<AdminDashboardPage />} />
              <Route path="products" element={<AdminProductsPage />} />
              <Route path="inventory" element={<AdminInventoryPage />} />
              <Route path="orders" element={<AdminOrdersPage />} />
              <Route
                path="categories-brands"
                element={<AdminCategoriesBrandsPage />}
              />
              <Route path="coupons" element={<AdminCouponsPage />} />
              <Route path="customers" element={<AdminCustomersPage />} />
            </Route>

            {/* Sales & POS Console */}
            <Route path="/sales" element={<SalesLayout />}>
              <Route index element={<SalesPosPage />} />
              <Route
                path="verifications"
                element={<SalesVerificationsPage />}
              />
            </Route>

            {/* 404 Catch-All */}
            <Route path="*" element={<NotFoundPage />} />
          </Routes>
        </Suspense>
      </main>

      {!isAdminRoute && <Footer />}
      {!isAdminRoute && <MobileBottomNav />}

      {/* Global Overlays */}
      <CartDrawer />
      <AuthModal />
      <ToastContainer />
      <TelegramBridge />
      <AiConciergeDrawer
        isOpen={isAiDrawerOpen}
        onOpen={() => setIsAiDrawerOpen(true)}
        onClose={() => setIsAiDrawerOpen(false)}
      />
    </div>
  );
};

export default App;
