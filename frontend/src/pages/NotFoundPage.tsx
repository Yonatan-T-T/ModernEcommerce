import React from 'react';
import { Link } from 'react-router-dom';
import { SeoHead } from '@/components/common/SeoHead';
import { useTranslation } from '@/i18n/translations';
import { ArrowLeft, Sparkles } from 'lucide-react';

export const NotFoundPage: React.FC = () => {
  const { t } = useTranslation();
  return (
    <div className="min-h-[65dvh] flex items-center justify-center px-4 py-16">
      <SeoHead
        title="Page Not Found | Lumina Beauty"
        description="The page you are looking for could not be found. Browse skincare, makeup and fragrance from many brands."
      />
      <div className="max-w-md w-full text-center space-y-5 bg-white dark:bg-charcoal-800/80 p-8 sm:p-10 rounded-3xl border border-lumina-200 dark:border-white/10 shadow-luxury">
        <span className="inline-flex items-center gap-1.5 px-3 py-1 rounded-full bg-roseGold/15 text-roseGold text-[11px] font-bold uppercase tracking-widest">
          <Sparkles className="w-3.5 h-3.5" />
          404
        </span>
        <h1 className="font-serif text-3xl sm:text-4xl font-bold text-charcoal-900 dark:text-white">
          {t('notFound.title')}
        </h1>
        <p className="text-xs sm:text-sm text-charcoal-500 dark:text-lumina-400 leading-relaxed">
          {t('notFound.desc')}
        </p>
        <div className="flex flex-col sm:flex-row items-center justify-center gap-3 pt-2">
          <Link
            to="/"
            className="w-full sm:w-auto px-6 py-3 rounded-full bg-charcoal-900 dark:bg-lumina-100 text-white dark:text-charcoal-900 text-xs font-semibold uppercase tracking-wider hover:bg-roseGold dark:hover:bg-roseGold dark:hover:text-white transition-colors inline-flex items-center justify-center gap-2"
          >
            <ArrowLeft className="w-4 h-4" />
            {t('notFound.home')}
          </Link>
          <Link
            to="/shop"
            className="w-full sm:w-auto px-6 py-3 rounded-full border border-charcoal-300 dark:border-charcoal-600 text-charcoal-900 dark:text-white text-xs font-semibold uppercase tracking-wider hover:border-roseGold hover:text-roseGold transition-colors"
          >
            {t('notFound.shop')}
          </Link>
        </div>
      </div>
    </div>
  );
};
