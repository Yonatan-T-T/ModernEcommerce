import React, { useEffect, useRef, useState } from 'react';
import { Link } from 'react-router-dom';
import { useDispatch } from 'react-redux';
import { motion, AnimatePresence } from 'framer-motion';
import {
  AiProductRecommendation,
  fetchAiRecommendations,
} from '@/api/queries';
import { addToCart } from '@/store/slices/cartSlice';
import { showToast } from '@/store/slices/toastSlice';
import { useTranslation } from '@/i18n/translations';
import { formatPrice } from '@/utils/cn';
import {
  Sparkles,
  Send,
  ShoppingBag,
  ArrowRight,
  Check,
  Star,
  RotateCcw,
  SlidersHorizontal,
  Droplets,
  X,
  MessageSquare,
  ListChecks,
} from 'lucide-react';
import { AiGuidedQuiz, GuidedQuizSubmission } from './AiGuidedQuiz';

interface ChatTurn {
  id: string;
  role: 'user' | 'assistant';
  content: string;
  profileSummary?: string;
  usedLlm?: boolean;
  recommendations?: AiProductRecommendation[];
}

interface AiBeautyAssistantProps {
  compact?: boolean;
  onNavigate?: () => void;
}

const SKIN_TYPES = ['Dry', 'Oily', 'Combination', 'Sensitive', 'Normal'];
const HAIR_TYPES = ['Dry & Frizzy', 'Fine & Flat', 'Curly & Textured', 'Oily Scalp', 'Color-Treated'];

const QUICK_PROMPTS_EN = [
  'My skin feels dry and tight, and I want to reduce fine lines.',
  'My hair is frizzy and dry—what gives shine without feeling greasy?',
  'I have oily, sensitive skin and want a lightweight glow routine.',
  'Suggest a complete beauty gift under ETB 150.',
];

const QUICK_PROMPTS_AM = [
  'ቆዳዬ ደረቅ ነው፣ ጥልቅ እርጥበት እና ብሩህነት እፈልጋለሁ።',
  'ፀጉሬ ደረቅ እና ተንሳፋፊ ነው፤ ብሩህነት የሚሰጥ ምርት ምከሩኝ።',
  'ቅባታማ እና ስሱ ቆዳ አለኝ፤ ቀላል የፊት እንክብካቤ እፈልጋለሁ።',
  'ከ ETB 150 በታች ምርጥ የውበት ስጦታ ምከሩኝ።',
];

export const AiBeautyAssistant: React.FC<AiBeautyAssistantProps> = ({
  compact = false,
  onNavigate,
}) => {
  const dispatch = useDispatch();
  const { t, language } = useTranslation();

  const [messages, setMessages] = useState<ChatTurn[]>([]);
  const [mode, setMode] = useState<'chat' | 'quiz'>('chat');
  const [input, setInput] = useState('');
  const [skinType, setSkinType] = useState<string>('');
  const [hairType, setHairType] = useState<string>('');
  const [showFilters, setShowFilters] = useState(false);
  const [isLoading, setIsLoading] = useState(false);
  const [errorMsg, setErrorMsg] = useState<string | null>(null);
  const [selectedVariants, setSelectedVariants] = useState<Record<number, number>>({});
  const [addedIds, setAddedIds] = useState<Record<number, boolean>>({});

  const scrollRef = useRef<HTMLDivElement | null>(null);

  useEffect(() => {
    if (scrollRef.current) {
      scrollRef.current.scrollTop = scrollRef.current.scrollHeight;
    }
  }, [messages, isLoading]);

  const sendMessage = async (
    overrideText?: string,
    overrides?: { skinType?: string; hairType?: string; maxBudget?: number }
  ) => {
    const activeSkin = overrides?.skinType ?? skinType;
    const activeHair = overrides?.hairType ?? hairType;
    const text = (overrideText ?? input).trim();
    if (!text && !activeSkin && !activeHair) return;
    if (isLoading) return;

    const displayMessage =
      text ||
      [activeSkin && `${activeSkin} skin`, activeHair && `${activeHair} hair`]
        .filter(Boolean)
        .join(', ');

    const userTurn: ChatTurn = {
      id: `user-${Date.now()}`,
      role: 'user',
      content: displayMessage,
    };

    const nextHistory = [...messages, userTurn];
    setMessages(nextHistory);
    if (!overrideText) setInput('');
    setErrorMsg(null);
    setIsLoading(true);

    try {
      const response = await fetchAiRecommendations({
        message: displayMessage,
        skinType: activeSkin || undefined,
        hairType: activeHair || undefined,
        maxBudget: overrides?.maxBudget,
        language,
        history: nextHistory.slice(-6).map((m) => ({ role: m.role, content: m.content })),
      });

      const assistantTurn: ChatTurn = {
        id: `assistant-${Date.now()}`,
        role: 'assistant',
        content: response.reply,
        profileSummary: response.profileSummary,
        usedLlm: response.usedLlm,
        recommendations: response.recommendations,
      };
      setMessages((prev) => [...prev, assistantTurn]);
    } catch {
      setErrorMsg(
        language === 'am'
          ? 'ይቅርታ፣ AI አገልግሎቱን ማግኘት አልተቻለም። እባክዎ ቆይተው እንደገና ይሞክሩ።'
          : 'Could not reach Lumina AI right now. Please make sure the API is running and try again.'
      );
    } finally {
      setIsLoading(false);
    }
  };

  const handleAddToBag = (rec: AiProductRecommendation) => {
    const { product, recommendedVariantId } = rec;
    const chosenVariantId = selectedVariants[product.id] ?? recommendedVariantId;
    const chosenVariant =
      product.variants?.find((v) => v.id === chosenVariantId) ?? product.variants?.[0];

    dispatch(
      addToCart({
        productId: product.id,
        productVariantId: chosenVariant?.id,
        name: product.name,
        variantName: chosenVariant?.variantName,
        imageUrl: product.primaryImageUrl || product.images?.[0]?.imageUrl,
        price: chosenVariant?.price ?? product.price,
        costPrice: chosenVariant?.costPrice ?? product.costPrice,
        weightGrams: chosenVariant?.weightGrams ?? product.weightGrams ?? 150,
        quantity: 1,
        maxStock: chosenVariant?.stockQuantity ?? product.stockQuantity,
      })
    );

    dispatch(showToast({ message: `Added ${product.name} to your cart` }));
    setAddedIds((prev) => ({ ...prev, [product.id]: true }));
    setTimeout(() => {
      setAddedIds((prev) => ({ ...prev, [product.id]: false }));
    }, 1800);
  };

  const handleReset = () => {
    setMessages([]);
    setInput('');
    setSkinType('');
    setHairType('');
    setErrorMsg(null);
  };

  const handleQuizSubmit = (submission: GuidedQuizSubmission) => {
    if (submission.skinType) setSkinType(submission.skinType);
    if (submission.hairType) setHairType(submission.hairType);
    setMode('chat');
    setShowFilters(false);
    sendMessage(submission.message, {
      skinType: submission.skinType,
      hairType: submission.hairType,
      maxBudget: submission.maxBudget,
    });
  };

  const quickPrompts = language === 'am' ? QUICK_PROMPTS_AM : QUICK_PROMPTS_EN;

  return (
    <div
      className={`flex flex-col bg-white dark:bg-charcoal-900 ${
        compact
          ? 'h-full'
          : 'rounded-3xl border border-lumina-200/80 dark:border-white/10 shadow-luxury min-h-[600px] max-h-[78vh]'
      } overflow-hidden`}
    >
      {/* Top Bar: Mode Switcher (Ask AI / Guided Quiz), Profile Pills & Reset */}
      <div className="px-4 sm:px-6 py-3 border-b border-lumina-200/70 dark:border-white/10 bg-lumina-50/70 dark:bg-charcoal-950/50 flex flex-wrap items-center justify-between gap-2">
        <div className="flex items-center gap-2 flex-wrap">
          {/* Segmented Mode Switcher */}
          <div className="inline-flex p-0.5 rounded-full bg-lumina-200/70 dark:bg-charcoal-800 border border-lumina-300/60 dark:border-white/10">
            <button
              type="button"
              onClick={() => setMode('chat')}
              className={`inline-flex items-center gap-1.5 px-3 py-1 rounded-full text-xs font-semibold transition-all ${
                mode === 'chat'
                  ? 'bg-white dark:bg-charcoal-900 text-charcoal-900 dark:text-white shadow-xs'
                  : 'text-charcoal-600 dark:text-lumina-400 hover:text-charcoal-900 dark:hover:text-white'
              }`}
            >
              <MessageSquare className="w-3 h-3 text-roseGold" />
              <span>{language === 'am' ? 'AI ጠይቅ' : 'Ask AI'}</span>
            </button>
            <button
              type="button"
              onClick={() => setMode('quiz')}
              className={`inline-flex items-center gap-1.5 px-3 py-1 rounded-full text-xs font-semibold transition-all ${
                mode === 'quiz'
                  ? 'bg-white dark:bg-charcoal-900 text-charcoal-900 dark:text-white shadow-xs'
                  : 'text-charcoal-600 dark:text-lumina-400 hover:text-charcoal-900 dark:hover:text-white'
              }`}
            >
              <ListChecks className="w-3 h-3 text-roseGold" />
              <span>{language === 'am' ? 'ጥያቄዎችን መልስ' : 'Quick Quiz'}</span>
            </button>
          </div>

          {mode === 'chat' && (
            <button
              type="button"
              onClick={() => setShowFilters((s) => !s)}
              className={`inline-flex items-center gap-1.5 px-3 py-1.5 rounded-full text-xs font-medium border transition-colors ${
                showFilters || skinType || hairType
                  ? 'border-roseGold bg-roseGold/10 text-roseGold'
                  : 'border-lumina-300 dark:border-white/15 text-charcoal-700 dark:text-lumina-300 hover:border-roseGold/50'
              }`}
            >
              <SlidersHorizontal className="w-3.5 h-3.5" />
              <span>
                {language === 'am' ? 'መገለጫ' : 'Tags'}
                {(skinType || hairType) && ` (${[skinType, hairType].filter(Boolean).length})`}
              </span>
            </button>
          )}

          {skinType && (
            <span className="inline-flex items-center gap-1 px-2.5 py-1 rounded-full bg-roseGold/15 text-roseGold text-[11px] font-semibold">
              {skinType}
              <button type="button" onClick={() => setSkinType('')} aria-label="Clear skin type">
                <X className="w-3 h-3" />
              </button>
            </span>
          )}
          {hairType && (
            <span className="inline-flex items-center gap-1 px-2.5 py-1 rounded-full bg-roseGold/15 text-roseGold text-[11px] font-semibold">
              {hairType}
              <button type="button" onClick={() => setHairType('')} aria-label="Clear hair type">
                <X className="w-3 h-3" />
              </button>
            </span>
          )}
        </div>

        {messages.length > 0 && (
          <button
            type="button"
            onClick={handleReset}
            className="inline-flex items-center gap-1.5 text-xs font-medium text-charcoal-500 dark:text-lumina-400 hover:text-roseGold transition-colors"
          >
            <RotateCcw className="w-3.5 h-3.5" />
            <span>{language === 'am' ? 'አዲስ ውይይት' : 'New Chat'}</span>
          </button>
        )}
      </div>

      {/* Collapsible Quick Profile Selector */}
      <AnimatePresence>
        {showFilters && (
          <motion.div
            initial={{ height: 0, opacity: 0 }}
            animate={{ height: 'auto', opacity: 1 }}
            exit={{ height: 0, opacity: 0 }}
            className="overflow-hidden border-b border-lumina-200/70 dark:border-white/10 bg-lumina-50/40 dark:bg-charcoal-800/40"
          >
            <div className="px-4 sm:px-6 py-3.5 space-y-3">
              <div className="space-y-1.5">
                <span className="text-[10px] font-bold uppercase tracking-widest text-charcoal-500 dark:text-lumina-400">
                  {language === 'am' ? 'የቆዳ ዓይነት (አማራጭ)' : 'Skin Type (Optional)'}
                </span>
                <div className="flex flex-wrap gap-1.5">
                  {SKIN_TYPES.map((st) => (
                    <button
                      key={st}
                      type="button"
                      onClick={() => setSkinType((prev) => (prev === st ? '' : st))}
                      className={`px-3 py-1 rounded-full text-xs font-medium border transition-colors ${
                        skinType === st
                          ? 'border-roseGold bg-roseGold text-white'
                          : 'border-lumina-200 dark:border-white/10 text-charcoal-700 dark:text-lumina-200 hover:border-roseGold'
                      }`}
                    >
                      {st}
                    </button>
                  ))}
                </div>
              </div>

              <div className="space-y-1.5">
                <span className="text-[10px] font-bold uppercase tracking-widest text-charcoal-500 dark:text-lumina-400">
                  {language === 'am' ? 'የፀጉር ዓይነት (አማራጭ)' : 'Hair Texture (Optional)'}
                </span>
                <div className="flex flex-wrap gap-1.5">
                  {HAIR_TYPES.map((ht) => (
                    <button
                      key={ht}
                      type="button"
                      onClick={() => setHairType((prev) => (prev === ht ? '' : ht))}
                      className={`px-3 py-1 rounded-full text-xs font-medium border transition-colors ${
                        hairType === ht
                          ? 'border-roseGold bg-roseGold text-white'
                          : 'border-lumina-200 dark:border-white/10 text-charcoal-700 dark:text-lumina-200 hover:border-roseGold'
                      }`}
                    >
                      {ht}
                    </button>
                  ))}
                </div>
              </div>
            </div>
          </motion.div>
        )}
      </AnimatePresence>

      {/* Guided Quiz Mode OR Conversation Stream */}
      {mode === 'quiz' ? (
        <div className="flex-1 min-h-0">
          <AiGuidedQuiz onSubmit={handleQuizSubmit} onCancel={() => setMode('chat')} />
        </div>
      ) : (
      <>
      <div ref={scrollRef} className="flex-1 overflow-y-auto px-4 sm:px-6 py-5 space-y-6">
        {messages.length === 0 ? (
          <div className="py-4 sm:py-8 space-y-6 max-w-2xl mx-auto text-center">
            <div className="w-12 h-12 rounded-2xl bg-gradient-to-br from-roseGold to-lumina-500 text-white flex items-center justify-center mx-auto shadow-lg">
              <Sparkles className="w-6 h-6" />
            </div>
            <div className="space-y-2">
              <h3 className="font-serif text-xl sm:text-2xl font-semibold text-charcoal-900 dark:text-white">
                {language === 'am'
                  ? 'ስለ ቆዳዎ ወይም ፀጉርዎ ማንኛውንም ነገር ይጠይቁኝ'
                  : 'Tell me about your skin, hair, or beauty goals'}
              </h3>
              <p className="text-xs sm:text-sm text-charcoal-600 dark:text-lumina-300 leading-relaxed">
                {language === 'am'
                  ? 'የቆዳ ዓይነትዎን፣ ያጋጠመዎትን ችግር ወይም በጀትዎን በነፃነት ይጻፉ — ለእርስዎ የሚስማሙ ምርቶችን ከማብራሪያ ጋር እመርጥልዎታለሁ።'
                  : 'Describe your skin or hair concerns in your own words, or tap a quick prompt below. I will match you with real Lumina formulas and explain why each fits.'}
              </p>
            </div>

            <div className="grid grid-cols-1 sm:grid-cols-2 gap-2.5 text-left">
              {quickPrompts.map((prompt, idx) => (
                <button
                  key={idx}
                  type="button"
                  onClick={() => sendMessage(prompt)}
                  className="p-3.5 rounded-2xl border border-lumina-200 dark:border-white/10 bg-lumina-50/70 dark:bg-charcoal-800/60 hover:border-roseGold hover:bg-roseGold/5 text-xs text-charcoal-700 dark:text-lumina-200 transition-all flex items-start gap-2.5 group"
                >
                  <Sparkles className="w-3.5 h-3.5 text-roseGold shrink-0 mt-0.5 group-hover:scale-110 transition-transform" />
                  <span className="leading-relaxed">{prompt}</span>
                </button>
              ))}
            </div>

            <div className="pt-1">
              <button
                type="button"
                onClick={() => setMode('quiz')}
                className="inline-flex items-center gap-2 px-5 py-2.5 rounded-full border border-roseGold/40 bg-roseGold/10 text-roseGold text-xs font-semibold hover:bg-roseGold hover:text-white transition-all"
              >
                <ListChecks className="w-4 h-4" />
                <span>
                  {language === 'am'
                    ? 'አጫጭር ጥያቄዎችን መልሰው ምክር ያግኙ'
                    : 'Prefer answering quick questions? Try Guided Quiz'}
                </span>
              </button>
            </div>
          </div>
        ) : (
          messages.map((msg) => (
            <div
              key={msg.id}
              className={`flex flex-col ${msg.role === 'user' ? 'items-end' : 'items-start'} space-y-3`}
            >
              {msg.role === 'user' ? (
                <div className="max-w-[85%] sm:max-w-[75%] px-4 py-3 rounded-2xl rounded-br-sm bg-charcoal-900 dark:bg-lumina-100 text-white dark:text-charcoal-900 text-xs sm:text-sm leading-relaxed shadow-sm">
                  {msg.content}
                </div>
              ) : (
                <div className="w-full space-y-4">
                  <div className="max-w-2xl rounded-2xl rounded-tl-sm bg-lumina-100/80 dark:bg-charcoal-800/90 border border-lumina-200/80 dark:border-white/10 px-4 py-3.5 space-y-2">
                    <div className="flex items-center justify-between gap-2">
                      <span className="inline-flex items-center gap-1.5 text-[10px] font-bold uppercase tracking-widest text-roseGold">
                        <Sparkles className="w-3 h-3" />
                        <span>{msg.usedLlm ? 'Lumina Gemini AI' : 'Lumina AI'}</span>
                      </span>
                      {msg.profileSummary && (
                        <span className="text-[10px] font-semibold px-2.5 py-0.5 rounded-full bg-white/80 dark:bg-charcoal-900 text-charcoal-700 dark:text-lumina-300 border border-lumina-200/70 dark:border-white/10">
                          {msg.profileSummary}
                        </span>
                      )}
                    </div>
                    <p className="text-xs sm:text-sm text-charcoal-800 dark:text-lumina-100 leading-relaxed">
                      {msg.content}
                    </p>
                  </div>

                  {/* Recommended Product Cards */}
                  {msg.recommendations && msg.recommendations.length > 0 && (
                    <div
                      className={`grid gap-4 ${
                        compact
                          ? 'grid-cols-1'
                          : 'grid-cols-1 md:grid-cols-2 lg:grid-cols-3'
                      }`}
                    >
                      {msg.recommendations.map((rec) => {
                        const { product, recommendedVariantId, matchScore, routineStep, reasons } = rec;
                        const activeVariantId = selectedVariants[product.id] ?? recommendedVariantId;
                        const activeVariant =
                          product.variants?.find((v) => v.id === activeVariantId) ??
                          product.variants?.[0];
                        const displayPrice = activeVariant?.price ?? product.price;
                        const isAdded = !!addedIds[product.id];
                        const imageUrl =
                          product.primaryImageUrl ||
                          product.images?.[0]?.imageUrl ||
                          'https://images.unsplash.com/photo-1556228720-195a672e8a03?auto=format&fit=crop&q=80&w=800';

                        return (
                          <div
                            key={product.id}
                            className="flex flex-col bg-white dark:bg-charcoal-800/80 rounded-2xl border border-lumina-200 dark:border-white/10 overflow-hidden shadow-sm hover:shadow-luxury transition-all"
                          >
                            <div className="flex gap-3.5 p-3.5">
                              <Link
                                to={`/product/${product.slug}`}
                                onClick={onNavigate}
                                className="w-20 h-24 rounded-xl overflow-hidden bg-lumina-100 dark:bg-charcoal-900 shrink-0"
                              >
                                <img
                                  src={imageUrl}
                                  alt={product.name}
                                  className="w-full h-full object-cover"
                                />
                              </Link>
                              <div className="min-w-0 flex-1 space-y-1">
                                <div className="flex items-center justify-between gap-2">
                                  <span className="text-[10px] font-bold uppercase tracking-wider text-roseGold truncate">
                                    {routineStep}
                                  </span>
                                  <span className="shrink-0 px-2 py-0.5 rounded-full bg-roseGold/15 text-roseGold text-[10px] font-bold">
                                    {matchScore}% Match
                                  </span>
                                </div>
                                <Link
                                  to={`/product/${product.slug}`}
                                  onClick={onNavigate}
                                  className="block font-serif text-sm font-semibold text-charcoal-900 dark:text-white hover:text-roseGold line-clamp-2"
                                >
                                  {product.name}
                                </Link>
                                <div className="flex items-center gap-2 text-xs text-charcoal-600 dark:text-lumina-300">
                                  <span className="font-semibold text-charcoal-900 dark:text-white">
                                    {formatPrice(displayPrice)}
                                  </span>
                                  <span>·</span>
                                  <span className="inline-flex items-center gap-0.5 text-amber-500">
                                    <Star className="w-3 h-3 fill-current" />
                                    {product.rating.toFixed(1)}
                                  </span>
                                </div>
                              </div>
                            </div>

                            {product.variants && product.variants.length > 1 && (
                              <div className="px-3.5 pb-2 flex flex-wrap gap-1.5">
                                {product.variants.slice(0, 4).map((v) => (
                                  <button
                                    key={v.id}
                                    type="button"
                                    onClick={() =>
                                      setSelectedVariants((prev) => ({ ...prev, [product.id]: v.id }))
                                    }
                                    className={`px-2 py-0.5 rounded-md text-[10px] font-medium border transition-colors ${
                                      activeVariant?.id === v.id
                                        ? 'border-roseGold bg-roseGold/10 text-roseGold'
                                        : 'border-lumina-200 dark:border-white/10 text-charcoal-600 dark:text-lumina-300'
                                    }`}
                                  >
                                    {v.size || v.shade || v.variantName}
                                  </button>
                                ))}
                              </div>
                            )}

                            {/* Why This Product */}
                            <div className="mx-3.5 mb-3 rounded-xl bg-lumina-50 dark:bg-charcoal-900/70 border border-lumina-200/70 dark:border-white/10 p-2.5 space-y-1">
                              <div className="flex items-center gap-1 text-[10px] font-bold uppercase tracking-wider text-roseGold">
                                <Droplets className="w-3 h-3" />
                                <span>{t('skinAi.whyThis')}</span>
                              </div>
                              <ul className="space-y-1">
                                {reasons.map((reason, rIdx) => (
                                  <li
                                    key={rIdx}
                                    className="flex items-start gap-1.5 text-[11px] text-charcoal-700 dark:text-lumina-200 leading-snug"
                                  >
                                    <Check className="w-3 h-3 text-roseGold shrink-0 mt-0.5" />
                                    <span>{reason}</span>
                                  </li>
                                ))}
                              </ul>
                            </div>

                            {/* Actions */}
                            <div className="mt-auto px-3.5 pb-3.5 grid grid-cols-2 gap-2">
                              <button
                                type="button"
                                onClick={() => handleAddToBag(rec)}
                                className={`py-2 px-3 rounded-full text-[11px] font-semibold uppercase tracking-wider flex items-center justify-center gap-1.5 transition-all ${
                                  isAdded
                                    ? 'bg-emerald-600 text-white'
                                    : 'bg-charcoal-900 dark:bg-lumina-100 text-white dark:text-charcoal-900 hover:bg-roseGold dark:hover:bg-roseGold dark:hover:text-white'
                                }`}
                              >
                                {isAdded ? (
                                  <Check className="w-3.5 h-3.5" />
                                ) : (
                                  <ShoppingBag className="w-3.5 h-3.5" />
                                )}
                                <span>{isAdded ? t('skinAi.added') : t('skinAi.addToBag')}</span>
                              </button>
                              <Link
                                to={`/product/${product.slug}`}
                                onClick={onNavigate}
                                className="py-2 px-3 rounded-full border border-charcoal-300 dark:border-white/15 text-charcoal-800 dark:text-lumina-100 text-[11px] font-semibold uppercase tracking-wider hover:border-roseGold hover:text-roseGold transition-colors flex items-center justify-center gap-1"
                              >
                                <span>{t('skinAi.shopNow')}</span>
                                <ArrowRight className="w-3 h-3" />
                              </Link>
                            </div>
                          </div>
                        );
                      })}
                    </div>
                  )}
                </div>
              )}
            </div>
          ))
        )}

        {isLoading && (
          <div className="flex items-center gap-2.5 px-4 py-3 rounded-2xl bg-lumina-100/80 dark:bg-charcoal-800/80 w-fit border border-lumina-200/70 dark:border-white/10">
            <Sparkles className="w-4 h-4 text-roseGold animate-spin" />
            <span className="text-xs text-charcoal-600 dark:text-lumina-300">
              {language === 'am'
                ? 'AI ለእርስዎ የሚስማሙ ምርቶችን በመምረጥ ላይ ነው...'
                : 'Analyzing your skin & hair needs...'}
            </span>
          </div>
        )}

        {errorMsg && (
          <div className="p-3 rounded-xl bg-red-50 dark:bg-red-500/10 border border-red-200 dark:border-red-500/30 text-xs text-red-700 dark:text-red-300">
            {errorMsg}
          </div>
        )}
      </div>

      {/* Prompt Composer */}
      <form
        onSubmit={(e) => {
          e.preventDefault();
          sendMessage();
        }}
        className="p-3 sm:p-4 border-t border-lumina-200/70 dark:border-white/10 bg-white dark:bg-charcoal-900"
      >
        <div className="flex items-center gap-2 bg-lumina-50 dark:bg-charcoal-800 border border-lumina-300/80 dark:border-white/10 rounded-full pl-4 pr-1.5 py-1.5 focus-within:border-roseGold transition-colors">
          <input
            type="text"
            value={input}
            onChange={(e) => setInput(e.target.value)}
            placeholder={
              language === 'am'
                ? 'የቆዳ ወይም የፀጉር ችግርዎን ይጻፉ...'
                : 'Describe your skin or hair type & concerns...'
            }
            className="flex-1 bg-transparent text-xs sm:text-sm text-charcoal-900 dark:text-white placeholder:text-charcoal-400 focus:outline-none"
          />
          <button
            type="submit"
            disabled={isLoading || (!input.trim() && !skinType && !hairType)}
            className="p-2.5 rounded-full bg-roseGold text-white hover:bg-roseGold-dark disabled:opacity-40 transition-all shrink-0"
            aria-label="Send"
          >
            <Send className="w-4 h-4" />
          </button>
        </div>
      </form>
      </>
      )}
    </div>
  );
};
