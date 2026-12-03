import React from "react";
import { Link, useLocation } from "react-router-dom";
import { AnimatePresence, motion } from "framer-motion";
import { AiBeautyAssistant } from "./AiBeautyAssistant";
import { useTranslation } from "@/i18n/translations";
import { Sparkles, X, Maximize2 } from "lucide-react";

interface AiConciergeDrawerProps {
  isOpen: boolean;
  onOpen: () => void;
  onClose: () => void;
}

export const AiConciergeDrawer: React.FC<AiConciergeDrawerProps> = ({
  isOpen,
  onOpen,
  onClose,
}) => {
  const location = useLocation();
  const { language } = useTranslation();

  const isHiddenRoute =
    location.pathname.startsWith("/admin") ||
    location.pathname.startsWith("/sales") ||
    location.pathname === "/skin-ai";

  return (
    <>
      {/* Sleek Floating AI Launcher */}
      {!isHiddenRoute && !isOpen && (
        <motion.button
          type="button"
          initial={{ opacity: 0, scale: 0.9, y: 12 }}
          animate={{ opacity: 1, scale: 1, y: 0 }}
          whileHover={{ scale: 1.04 }}
          whileTap={{ scale: 0.97 }}
          onClick={onOpen}
          className="fixed bottom-20 right-4 md:bottom-6 md:right-6 z-40 group flex items-center gap-2.5 pl-3.5 pr-4 py-3 rounded-full bg-charcoal-900/95 dark:bg-lumina-100/95 text-white dark:text-charcoal-900 backdrop-blur-xl shadow-2xl border border-roseGold/40 hover:border-roseGold transition-all"
          aria-label="Open Lumina AI Beauty Advisor"
        >
          <span className="w-7 h-7 rounded-full bg-gradient-to-br from-roseGold to-lumina-500 text-white flex items-center justify-center shadow-sm">
            <Sparkles className="w-3.5 h-3.5" />
          </span>
          <span className="text-xs font-semibold tracking-wide">
            {language === "am" ? "AI አማካሪ" : "Ask Skin AI"}
          </span>
        </motion.button>
      )}

      {/* Slide-Over AI Concierge Drawer */}
      <AnimatePresence>
        {isOpen && (
          <div className="fixed inset-0 z-50 flex justify-end">
            {/* Backdrop */}
            <motion.div
              initial={{ opacity: 0 }}
              animate={{ opacity: 1 }}
              exit={{ opacity: 0 }}
              onClick={onClose}
              className="fixed inset-0 bg-black/45 backdrop-blur-xs"
            />

            {/* Drawer Panel */}
            <motion.aside
              initial={{ x: "100%" }}
              animate={{ x: 0 }}
              exit={{ x: "100%" }}
              transition={{ type: "spring", damping: 28, stiffness: 260 }}
              className="relative z-10 w-full max-w-lg h-full bg-white dark:bg-charcoal-900 shadow-2xl border-l border-lumina-200 dark:border-white/10 flex flex-col"
            >
              {/* Drawer Header */}
              <div className="px-5 py-4 border-b border-lumina-200 dark:border-white/10 flex items-center justify-between bg-gradient-to-r from-lumina-100/80 via-white to-roseGold/10 dark:from-charcoal-950 dark:via-charcoal-900 dark:to-roseGold-dark/20">
                <div className="flex items-center gap-3">
                  <div className="w-9 h-9 rounded-2xl bg-gradient-to-br from-roseGold to-lumina-500 text-white flex items-center justify-center shadow-sm">
                    <Sparkles className="w-4 h-4" />
                  </div>
                  <div>
                    <h2 className="font-serif text-base font-bold text-charcoal-900 dark:text-white">
                      {language === "am"
                        ? "ሉሚና AI አማካሪ"
                        : "Lumina Skin & Hair AI"}
                    </h2>
                    <p className="text-[11px] text-charcoal-500 dark:text-lumina-400">
                      {language === "am"
                        ? "የግል የውበት እና የምርት አማካሪ"
                        : "Personal skin, hair & formula advisor"}
                    </p>
                  </div>
                </div>

                <div className="flex items-center gap-1.5">
                  <Link
                    to="/skin-ai"
                    onClick={onClose}
                    className="p-2 rounded-xl text-charcoal-500 dark:text-lumina-400 hover:text-roseGold hover:bg-lumina-100 dark:hover:bg-white/5 transition-colors"
                    title="Open full page"
                  >
                    <Maximize2 className="w-4 h-4" />
                  </Link>
                  <button
                    type="button"
                    onClick={onClose}
                    className="p-2 rounded-xl text-charcoal-500 dark:text-lumina-400 hover:text-charcoal-900 dark:hover:text-white hover:bg-lumina-100 dark:hover:bg-white/5 transition-colors"
                    aria-label="Close AI Advisor"
                  >
                    <X className="w-5 h-5" />
                  </button>
                </div>
              </div>

              {/* Assistant Body */}
              <div className="flex-1 min-h-0">
                <AiBeautyAssistant compact onNavigate={onClose} />
              </div>
            </motion.aside>
          </div>
        )}
      </AnimatePresence>
    </>
  );
};
