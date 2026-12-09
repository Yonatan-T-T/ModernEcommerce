import React, { useState } from "react";
import {
  Link,
  NavLink,
  Outlet,
  useNavigate,
  useLocation,
} from "react-router-dom";
import { useSelector, useDispatch } from "react-redux";
import { useQuery } from "@tanstack/react-query";
import { RootState } from "@/store/store";
import { logout } from "@/store/slices/authSlice";
import { toggleTheme, toggleLanguage } from "@/store/slices/themeAndConfigSlices";
import { fetchStockVerifications } from "@/api/queries";
import { NotificationBell } from "@/components/common/NotificationBell";
import { useTranslation } from "@/i18n/translations";
import {
  ShoppingBag,
  ClipboardCheck,
  Store,
  LogOut,
  ShieldCheck,
  Menu,
  X,
  Sun,
  Moon,
  ExternalLink,
  BadgeDollarSign,
} from "lucide-react";

export const SalesLayout: React.FC = () => {
  const { user, isAuthenticated } = useSelector(
    (state: RootState) => state.auth,
  );
  const { isDarkMode } = useSelector((state: RootState) => state.theme);
  const dispatch = useDispatch();
  const { t, language } = useTranslation();
  const navigate = useNavigate();
  const location = useLocation();

  const [isMobileNavOpen, setIsMobileNavOpen] = useState(false);

  const isAuthorized =
    isAuthenticated && (user?.role === "Sales" || user?.role === "Admin");

  const { data: pendingVerifications = [] } = useQuery({
    queryKey: ["stock-verifications", 0],
    queryFn: () => fetchStockVerifications(0),
    enabled: isAuthorized,
  });

  if (!isAuthorized) {
    return (
      <div className="min-h-screen flex items-center justify-center p-4 bg-lumina-50 dark:bg-charcoal-900">
        <div className="max-w-md w-full bg-white dark:bg-charcoal-800 p-8 rounded-3xl border border-lumina-200 dark:border-charcoal-700 text-center space-y-4 shadow-xl">
          <BadgeDollarSign className="w-12 h-12 text-emerald-500 mx-auto" />
          <h2 className="font-serif text-2xl font-bold text-charcoal-900 dark:text-white">
            {t("sales.accessTitle")}
          </h2>
          <p className="text-xs text-charcoal-500 dark:text-lumina-400">
            {t("sales.accessDesc")}
            {import.meta.env.DEV && (<>{" "}(Demo:{" "}
            <code className="bg-lumina-100 dark:bg-charcoal-900 px-1.5 py-0.5 rounded font-mono text-emerald-600 dark:text-emerald-400">
              sales@luminabeauty.com
            </code>
            )</>)}
          </p>
          <Link
            to="/"
            className="inline-block px-6 py-2.5 bg-charcoal-900 dark:bg-lumina-100 text-white dark:text-charcoal-900 rounded-full text-xs font-semibold uppercase tracking-wider hover:bg-roseGold transition-colors"
          >
            {t("sales.backToStore")}
          </Link>
        </div>
      </div>
    );
  }

  const navItems = [
    {
      to: "/sales",
      label: t("sales.navPos"),
      icon: ShoppingBag,
      end: true,
      badge: 0,
    },
    {
      to: "/sales/verifications",
      label: t("sales.navVerifications"),
      icon: ClipboardCheck,
      end: false,
      badge: pendingVerifications.length,
    },
  ];

  const currentItem = navItems.find((item) =>
    item.end
      ? location.pathname === item.to
      : location.pathname.startsWith(item.to),
  );

  return (
    <div className="min-h-[100dvh] flex bg-[#F8F9FA] dark:bg-[#0E0E11] text-charcoal-900 dark:text-lumina-100 font-sans transition-colors">
      {isMobileNavOpen && (
        <div
          className="fixed inset-0 z-40 bg-black/50 backdrop-blur-xs lg:hidden"
          onClick={() => setIsMobileNavOpen(false)}
        />
      )}

      <aside
        className={`fixed lg:sticky lg:top-0 lg:h-screen inset-y-0 left-0 z-50 w-64 bg-white dark:bg-[#141418] border-r border-slate-200/80 dark:border-white/10 flex flex-col justify-between shrink-0 transform transition-transform duration-200 ease-in-out ${
          isMobileNavOpen
            ? "translate-x-0"
            : "-translate-x-full lg:translate-x-0"
        }`}
      >
        <div className="flex flex-col h-full overflow-y-auto">
          <div className="p-6 border-b border-slate-100 dark:border-white/10 flex items-center justify-between">
            <Link to="/sales" className="flex items-center gap-3 group">
              <div className="w-9 h-9 rounded-xl bg-gradient-to-br from-emerald-600 to-teal-700 flex items-center justify-center text-white shadow-sm">
                <Store className="w-4 h-4" />
              </div>
              <div>
                <p className="font-serif text-lg font-bold tracking-wider uppercase text-slate-900 dark:text-white leading-none">
                  LUMINA
                </p>
                <span className="text-[10px] tracking-[0.2em] uppercase text-emerald-600 dark:text-emerald-400 font-bold block mt-0.5">
                  {t("sales.consoleShort")}
                </span>
              </div>
            </Link>
            <button
              onClick={() => setIsMobileNavOpen(false)}
              className="lg:hidden p-1.5 text-slate-400 hover:text-slate-700 dark:hover:text-white rounded-lg"
            >
              <X className="w-5 h-5" />
            </button>
          </div>

          <nav className="flex-1 px-3 py-5 space-y-1">
            <p className="px-3 mb-2 text-[10px] font-bold uppercase tracking-widest text-slate-400 dark:text-slate-500">
              {t("sales.navHeading")}
            </p>
            {navItems.map((item) => {
              const Icon = item.icon;
              return (
                <NavLink
                  key={item.to}
                  to={item.to}
                  end={item.end}
                  onClick={() => setIsMobileNavOpen(false)}
                  className={({ isActive }) =>
                    `flex items-center justify-between px-3 py-2.5 rounded-xl text-xs font-medium transition-all ${
                      isActive
                        ? "bg-emerald-500/10 text-emerald-700 dark:text-emerald-400 font-semibold"
                        : "text-slate-600 dark:text-slate-400 hover:bg-slate-100 dark:hover:bg-white/5 hover:text-slate-900 dark:hover:text-white"
                    }`
                  }
                >
                  <span className="flex items-center gap-2.5">
                    <Icon className="w-4 h-4 shrink-0" />
                    <span>{item.label}</span>
                  </span>
                  {item.badge > 0 && (
                    <span className="px-2 py-0.5 text-[10px] font-bold rounded-full bg-amber-500 text-white">
                      {item.badge}
                    </span>
                  )}
                </NavLink>
              );
            })}

            {user?.role === "Admin" && (
              <div className="pt-4 mt-4 border-t border-slate-100 dark:border-white/10">
                <Link
                  to="/admin"
                  className="flex items-center gap-2.5 px-3 py-2.5 rounded-xl text-xs font-medium text-roseGold hover:bg-roseGold/10 transition-colors"
                >
                  <ShieldCheck className="w-4 h-4 shrink-0" />
                  <span>{t("sales.toAdmin")}</span>
                </Link>
              </div>
            )}
          </nav>

          <div className="p-4 border-t border-slate-100 dark:border-white/10 space-y-2">
            <Link
              to="/"
              className="flex items-center justify-between px-3 py-2 rounded-xl text-xs text-slate-600 dark:text-slate-400 hover:bg-slate-100 dark:hover:bg-white/5 transition-colors"
            >
              <span>{t("sales.viewStore")}</span>
              <ExternalLink className="w-3.5 h-3.5" />
            </Link>
            <button
              onClick={() => {
                dispatch(logout());
                navigate("/");
              }}
              className="w-full flex items-center gap-2.5 px-3 py-2 rounded-xl text-xs text-red-500 hover:bg-red-500/10 transition-colors"
            >
              <LogOut className="w-4 h-4" />
              <span>{t("nav.signOut")}</span>
            </button>
          </div>
        </div>
      </aside>

      <div className="flex-1 flex flex-col min-w-0">
        <header className="h-16 bg-white/80 dark:bg-[#141418]/80 backdrop-blur-md border-b border-slate-200/80 dark:border-white/10 px-3 sm:px-8 flex items-center justify-between gap-2 sticky top-0 z-30">
          <div className="flex items-center gap-2 sm:gap-3 min-w-0">
            <button
              onClick={() => setIsMobileNavOpen(true)}
              aria-label={t("sales.menu")}
              className="lg:hidden p-2 -ml-1 shrink-0 rounded-xl text-slate-500 hover:bg-slate-100 dark:hover:bg-white/5"
            >
              <Menu className="w-5 h-5" />
            </button>
            <div className="text-xs text-slate-400 flex items-center gap-2 min-w-0 whitespace-nowrap">
              <span className="hidden sm:inline font-semibold text-slate-800 dark:text-white">
                {t("sales.title")}
              </span>
              <span className="hidden sm:inline">/</span>
              <span className="text-emerald-600 dark:text-emerald-400 font-semibold sm:font-medium truncate">
                {currentItem?.label || "POS"}
              </span>
            </div>
          </div>

          <div className="flex items-center gap-1 sm:gap-3 shrink-0">
            <button
              onClick={() => dispatch(toggleLanguage())}
              className="px-2 sm:px-2.5 py-1.5 rounded-xl text-xs font-semibold whitespace-nowrap text-slate-500 hover:bg-slate-100 dark:hover:bg-white/5 transition-colors"
              aria-label={t("common.switchLanguage")}
            >
              {language === "en" ? "አማ" : "EN"}
            </button>
            <button
              onClick={() => dispatch(toggleTheme())}
              className="p-2 rounded-xl text-slate-500 hover:bg-slate-100 dark:hover:bg-white/5 transition-colors"
              aria-label="Toggle theme"
            >
              {isDarkMode ? (
                <Sun className="w-4 h-4" />
              ) : (
                <Moon className="w-4 h-4" />
              )}
            </button>
            <NotificationBell
              buttonClassName="p-2 rounded-xl text-slate-500 hover:bg-slate-100 dark:hover:bg-white/5 transition-colors"
              badgeClassName="bg-emerald-600 text-white"
            />
            <div className="hidden sm:flex items-center gap-2.5 pl-3 border-l border-slate-200 dark:border-white/10">
              <div className="text-right">
                <p className="text-xs font-semibold text-slate-900 dark:text-white leading-tight">
                  {user?.fullName}
                </p>
                <p className="text-[10px] text-emerald-600 dark:text-emerald-400 font-medium">
                  {user?.role === "Admin" ? t("sales.roleAdmin") : t("sales.roleSales")}
                </p>
              </div>
              <div className="w-8 h-8 rounded-full bg-emerald-500/15 text-emerald-700 dark:text-emerald-400 flex items-center justify-center text-xs font-bold">
                {user?.fullName?.charAt(0).toUpperCase() || "S"}
              </div>
            </div>
          </div>
        </header>

        <main className="flex-1 p-4 sm:p-8 pb-24 lg:pb-8 max-w-7xl w-full mx-auto">
          <Outlet />
        </main>

        {/* Mobile Bottom Navigation */}
        <nav
          aria-label="Sales Mobile Navigation"
          className="lg:hidden fixed bottom-0 inset-x-0 z-40 bg-white/95 dark:bg-[#141418]/95 backdrop-blur-xl border-t border-slate-200/80 dark:border-white/10 pb-safe shadow-[0_-8px_30px_rgba(0,0,0,0.06)]"
        >
          <div className="grid grid-cols-3 min-h-[4rem] py-1 items-center px-2">
            <NavLink
              to="/sales"
              end
              className={({ isActive }) =>
                `flex flex-col items-center justify-center gap-1 py-1.5 rounded-xl transition-colors ${
                  isActive
                    ? "text-emerald-600 dark:text-emerald-400"
                    : "text-slate-500 dark:text-slate-400"
                }`
              }
            >
              <ShoppingBag className="w-4 h-4" />
              <span className="text-[10px] font-semibold">{t("sales.navPosShort")}</span>
            </NavLink>
            <NavLink
              to="/sales/verifications"
              className={({ isActive }) =>
                `relative flex flex-col items-center justify-center gap-1 py-1.5 rounded-xl transition-colors ${
                  isActive
                    ? "text-emerald-600 dark:text-emerald-400"
                    : "text-slate-500 dark:text-slate-400"
                }`
              }
            >
              <div className="relative">
                <ClipboardCheck className="w-4 h-4" />
                {pendingVerifications.length > 0 && (
                  <span className="absolute -top-1.5 -right-2.5 min-w-[15px] h-[15px] px-1 rounded-full bg-amber-500 text-white text-[9px] font-bold flex items-center justify-center">
                    {pendingVerifications.length}
                  </span>
                )}
              </div>
              <span className="text-[10px] font-semibold">{t("sales.navVerificationsShort")}</span>
            </NavLink>
            <button
              type="button"
              onClick={() => setIsMobileNavOpen(true)}
              className="flex flex-col items-center justify-center gap-1 py-1.5 rounded-xl text-slate-500 dark:text-slate-400"
            >
              <Menu className="w-4 h-4" />
              <span className="text-[10px] font-semibold">{t("sales.menu")}</span>
            </button>
          </div>
        </nav>
      </div>
    </div>
  );
};
