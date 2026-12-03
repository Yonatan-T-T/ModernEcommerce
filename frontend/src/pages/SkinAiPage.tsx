import React from "react";
import { AiBeautyAssistant } from "@/components/skin-ai/AiBeautyAssistant";
import { SeoHead } from "@/components/common/SeoHead";
import { useTranslation } from "@/i18n/translations";
import { Sparkles } from "lucide-react";

export const SkinAiPage: React.FC = () => {
  const { t } = useTranslation();

  return (
    <div className="min-h-[100dvh] bg-gradient-to-b from-lumina-100/70 via-lumina-50 to-lumina-50 dark:from-charcoal-950 dark:via-charcoal-900 dark:to-charcoal-900 py-8 sm:py-12 px-4 sm:px-6 lg:px-8 pb-24 sm:pb-16">
      <SeoHead
        title="Skin & Hair AI Concierge | Lumina Beauty"
        description="Get personalized skincare and haircare routine recommendations powered by Lumina Beauty's AI concierge."
      />
      <div className="max-w-5xl mx-auto space-y-6 sm:space-y-8">
        <div className="text-center max-w-2xl mx-auto space-y-3">
          <div className="inline-flex items-center gap-2 px-3.5 py-1.5 rounded-full bg-roseGold/15 border border-roseGold/30 text-roseGold text-xs font-semibold tracking-widest uppercase">
            <Sparkles className="w-3.5 h-3.5" />
            <span>{t("skinAi.badge")}</span>
          </div>
          <h1 className="font-serif text-3xl sm:text-4xl font-bold text-charcoal-900 dark:text-white leading-tight">
            {t("skinAi.pageTitle")}
          </h1>
          <p className="text-xs sm:text-sm text-charcoal-600 dark:text-lumina-300 leading-relaxed">
            {t("skinAi.pageSubtitle")}
          </p>
        </div>

        <AiBeautyAssistant />
      </div>
    </div>
  );
};
