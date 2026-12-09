import React, { useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { Category, Product } from '@/types';
import { ProductCard } from '@/components/common/ProductCard';
import { useTranslation } from '@/i18n/translations';
import {
  Search,
  Sparkles,
  ArrowRight,
  Flame,
  ShieldCheck,
  Truck,
  Star,
} from 'lucide-react';

interface MobileHomeViewProps {
  categories: Category[];
  featuredProducts: Product[];
  bestSellers: Product[];
  loadingFeatured: boolean;
  loadingBestSellers: boolean;
}

export const MobileHomeView: React.FC<MobileHomeViewProps> = ({
  categories,
  featuredProducts,
  bestSellers,
  loadingFeatured,
  loadingBestSellers,
}) => {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const [searchQuery, setSearchQuery] = useState('');

  const handleSearch = (e: React.FormEvent) => {
    e.preventDefault();
    if (searchQuery.trim()) {
      navigate(`/shop?search=${encodeURIComponent(searchQuery.trim())}`);
    } else {
      navigate('/shop');
    }
  };

  return (
    <div className="md:hidden pb-24 space-y-6 bg-lumina-50 dark:bg-charcoal-900">
      {/* 1. App-Style Search & Skin AI Quick Bar */}
      <div className="px-4 pt-3 space-y-3">
        <form onSubmit={handleSearch} className="flex items-center gap-2">
          <div className="relative flex-1">
            <Search className="w-4 h-4 text-charcoal-400 absolute left-3.5 top-1/2 -translate-y-1/2" />
            <input
              type="text"
              value={searchQuery}
              onChange={(e) => setSearchQuery(e.target.value)}
              placeholder={t("mobileHome.searchPlaceholder")}
              className="w-full pl-10 pr-4 py-2.5 rounded-2xl bg-white dark:bg-charcoal-800 border border-lumina-200 dark:border-white/10 text-xs text-charcoal-900 dark:text-white placeholder:text-charcoal-400 shadow-xs focus:outline-none focus:ring-1 focus:ring-roseGold"
            />
          </div>
          <button
            type="button"
            onClick={() => window.dispatchEvent(new CustomEvent('open-lumina-ai'))}
            className="shrink-0 p-2.5 rounded-2xl bg-gradient-to-br from-roseGold to-roseGold-dark text-white shadow-sm flex items-center gap-1.5 text-[11px] font-bold"
            aria-label="Open Skin AI"
          >
            <Sparkles className="w-4 h-4" />
            <span>AI</span>
          </button>
        </form>

        {/* 2. Category Story Rail */}
        <div className="flex gap-3 overflow-x-auto no-scrollbar py-1 -mx-4 px-4">
          <Link
            to="/shop"
            className="flex flex-col items-center gap-1.5 shrink-0 w-16"
          >
            <div className="w-14 h-14 rounded-2xl bg-gradient-to-br from-roseGold/20 to-amber-200/30 dark:from-roseGold/30 dark:to-charcoal-800 border border-roseGold/40 flex items-center justify-center text-roseGold shadow-xs">
              <Sparkles className="w-5 h-5" />
            </div>
            <span className="text-[10px] font-semibold text-charcoal-800 dark:text-lumina-200 text-center truncate w-full">
              {t("mobileHome.all")}
            </span>
          </Link>

          {categories.map((cat) => (
            <Link
              key={cat.id}
              to={`/shop?categoryId=${cat.id}`}
              className="flex flex-col items-center gap-1.5 shrink-0 w-16"
            >
              <div className="w-14 h-14 rounded-2xl overflow-hidden border-2 border-roseGold/30 p-0.5 bg-white dark:bg-charcoal-800 shadow-xs">
                <img
                  src={
                    cat.imageUrl ||
                    'https://images.unsplash.com/photo-1570172619644-dfd03ed5d881?w=400'
                  }
                  alt={cat.name}
                  className="w-full h-full object-cover rounded-[12px]"
                />
              </div>
              <span className="text-[10px] font-medium text-charcoal-700 dark:text-lumina-300 text-center truncate w-full">
                {cat.name}
              </span>
            </Link>
          ))}
        </div>
      </div>

      {/* 3. Compact Modern Hero Card */}
      <div className="px-4">
        <div className="relative h-64 rounded-3xl overflow-hidden shadow-lg border border-white/20">
          <img
            src="https://images.unsplash.com/photo-1522337360788-8b13dee7a37e?auto=format&fit=crop&q=80&w=900"
            alt="Lumina Beauty Collection"
            className="w-full h-full object-cover"
          />
          <div className="absolute inset-0 bg-gradient-to-t from-black/85 via-black/35 to-transparent" />
          <div className="absolute inset-x-5 bottom-5 space-y-2.5 text-white">
            <span className="inline-flex items-center gap-1 px-2.5 py-0.5 rounded-full bg-roseGold/90 text-[9px] font-bold uppercase tracking-widest">
              <Sparkles className="w-2.5 h-2.5" />
              {t('home.heroBadge')}
            </span>
            <h2 className="font-serif text-2xl font-bold leading-tight">
              {t('home.heroTitle1')}{' '}
              <span className="italic font-light text-roseGold-light">
                {t('home.heroTitle2')}
              </span>
            </h2>
            <div className="flex items-center gap-2 pt-0.5">
              <Link
                to="/shop"
                className="px-4 py-2 rounded-full bg-white text-charcoal-900 text-[11px] font-bold uppercase tracking-wider flex items-center gap-1 shadow-sm"
              >
                <span>{t("mobileHome.shopNow")}</span>
                <ArrowRight className="w-3.5 h-3.5" />
              </Link>
              <Link
                to="/shop?isBestSeller=true"
                className="px-4 py-2 rounded-full bg-white/15 backdrop-blur-md border border-white/25 text-white text-[11px] font-semibold uppercase tracking-wider"
              >
                {t("mobileHome.bestsellers")}
              </Link>
            </div>
          </div>
        </div>
      </div>

      {/* 4. Trending / Featured Horizontal Snap Carousel */}
      <section className="space-y-3">
        <div className="px-4 flex items-center justify-between">
          <div>
            <span className="text-[10px] font-bold uppercase tracking-widest text-roseGold">
              {t('home.editorsSelection')}
            </span>
            <h2 className="font-serif text-lg font-bold text-charcoal-900 dark:text-white">
              {t('home.featuredTitle')}
            </h2>
          </div>
          <Link
            to="/shop?isFeatured=true"
            className="text-[11px] font-semibold text-roseGold flex items-center gap-1"
          >
            <span>{t("mobileHome.seeAll")}</span>
            <ArrowRight className="w-3.5 h-3.5" />
          </Link>
        </div>

        {loadingFeatured ? (
          <div className="flex gap-3 px-4 overflow-hidden">
            {[1, 2, 3].map((n) => (
              <div
                key={n}
                className="w-44 h-64 shrink-0 rounded-2xl bg-lumina-200 dark:bg-charcoal-800 animate-pulse"
              />
            ))}
          </div>
        ) : (
          <div className="flex gap-3 overflow-x-auto snap-x snap-mandatory px-4 no-scrollbar pb-1">
            {featuredProducts.map((product) => (
              <div key={product.id} className="w-[46vw] max-w-[190px] shrink-0 snap-start">
                <ProductCard product={product} />
              </div>
            ))}
          </div>
        )}
      </section>

      {/* 5. Skin & Hair AI Concierge Card */}
      <div className="px-4">
        <div className="rounded-3xl bg-gradient-to-br from-charcoal-900 via-charcoal-800 to-roseGold-dark p-5 text-white shadow-md relative overflow-hidden">
          <div className="absolute -right-8 -top-8 w-32 h-32 rounded-full bg-roseGold/25 blur-2xl pointer-events-none" />
          <div className="relative z-10 space-y-2.5">
            <div className="inline-flex items-center gap-1.5 px-2.5 py-0.5 rounded-full bg-white/10 text-[10px] font-semibold uppercase tracking-wider text-roseGold-light">
              <Sparkles className="w-3 h-3" />
              <span>{t('skinAi.homeBannerEyebrow')}</span>
            </div>
            <h3 className="font-serif text-lg font-bold leading-snug">
              {t('skinAi.homeBannerTitle')}
            </h3>
            <p className="text-[11px] text-lumina-200/90 line-clamp-2">
              {t('skinAi.homeBannerDesc')}
            </p>
            <button
              type="button"
              onClick={() => window.dispatchEvent(new CustomEvent('open-lumina-ai'))}
              className="mt-1 px-4 py-2 rounded-full bg-white text-charcoal-900 text-[11px] font-bold uppercase tracking-wider inline-flex items-center gap-1.5"
            >
              <Sparkles className="w-3.5 h-3.5 text-roseGold" />
              <span>{t('skinAi.homeBannerBtn')}</span>
            </button>
          </div>
        </div>
      </div>

      {/* 6. Best Sellers Horizontal Carousel */}
      <section className="space-y-3">
        <div className="px-4 flex items-center justify-between">
          <div className="flex items-center gap-1.5">
            <Flame className="w-4 h-4 text-roseGold" />
            <h2 className="font-serif text-lg font-bold text-charcoal-900 dark:text-white">
              {t("mobileHome.bestsellers")}
            </h2>
          </div>
          <Link
            to="/shop?isBestSeller=true"
            className="text-[11px] font-semibold text-roseGold flex items-center gap-1"
          >
            <span>{t("mobileHome.seeAll")}</span>
            <ArrowRight className="w-3.5 h-3.5" />
          </Link>
        </div>

        {loadingBestSellers ? (
          <div className="flex gap-3 px-4 overflow-hidden">
            {[1, 2, 3].map((n) => (
              <div
                key={n}
                className="w-44 h-64 shrink-0 rounded-2xl bg-lumina-200 dark:bg-charcoal-800 animate-pulse"
              />
            ))}
          </div>
        ) : (
          <div className="flex gap-3 overflow-x-auto snap-x snap-mandatory px-4 no-scrollbar pb-1">
            {bestSellers.map((product) => (
              <div key={product.id} className="w-[46vw] max-w-[190px] shrink-0 snap-start">
                <ProductCard product={product} />
              </div>
            ))}
          </div>
        )}
      </section>

      {/* 7. Compact Trust Perks Grid */}
      <div className="px-4 grid grid-cols-3 gap-2.5">
        <div className="p-3 rounded-2xl bg-white dark:bg-charcoal-800 border border-lumina-200/70 dark:border-white/10 text-center space-y-1">
          <Truck className="w-4 h-4 text-roseGold mx-auto" />
          <p className="text-[10px] font-bold text-charcoal-900 dark:text-white">{t("mobileHome.deliveryTitle")}</p>
          <p className="text-[9px] text-charcoal-500 dark:text-lumina-400">{t("mobileHome.deliveryDesc")}</p>
        </div>
        <div className="p-3 rounded-2xl bg-white dark:bg-charcoal-800 border border-lumina-200/70 dark:border-white/10 text-center space-y-1">
          <ShieldCheck className="w-4 h-4 text-roseGold mx-auto" />
          <p className="text-[10px] font-bold text-charcoal-900 dark:text-white">{t("home.perkTrackTitle")}</p>
          <p className="text-[9px] text-charcoal-500 dark:text-lumina-400">{t("home.perkTrackDesc")}</p>
        </div>
        <div className="p-3 rounded-2xl bg-white dark:bg-charcoal-800 border border-lumina-200/70 dark:border-white/10 text-center space-y-1">
          <Star className="w-4 h-4 text-roseGold mx-auto" />
          <p className="text-[10px] font-bold text-charcoal-900 dark:text-white">{t("mobileHome.brandsTitle")}</p>
          <p className="text-[9px] text-charcoal-500 dark:text-lumina-400">{t("mobileHome.brandsDesc")}</p>
        </div>
      </div>
    </div>
  );
};
