import React, { useState } from 'react';
import { motion, AnimatePresence } from 'framer-motion';
import { useTranslation } from '@/i18n/translations';
import { Sparkles, Check, ArrowRight, ArrowLeft } from 'lucide-react';

export interface GuidedQuizSubmission {
  message: string;
  skinType?: string;
  hairType?: string;
  maxBudget?: number;
}

interface AiGuidedQuizProps {
  onSubmit: (payload: GuidedQuizSubmission) => void;
  onCancel?: () => void;
}

const TOTAL_STEPS = 4;

const SKIN_OPTIONS = [
  { value: 'Dry', en: 'Dry', am: 'ደረቅ' },
  { value: 'Oily', en: 'Oily', am: 'ቅባታማ' },
  { value: 'Combination', en: 'Combination', am: 'ድብልቅ' },
  { value: 'Sensitive', en: 'Sensitive', am: 'ስሱ' },
  { value: 'Normal', en: 'Normal', am: 'መደበኛ' },
];

const HAIR_OPTIONS = [
  { value: 'Dry & Frizzy', en: 'Dry & Frizzy', am: 'ደረቅ እና ተንሳፋፊ' },
  { value: 'Fine & Flat', en: 'Fine & Flat', am: 'ስስ ፀጉር' },
  { value: 'Curly & Textured', en: 'Curly & Textured', am: 'ጥቅልል ፀጉር' },
  { value: 'Oily Scalp', en: 'Oily Scalp', am: 'ቅባታማ ራስ ቆዳ' },
  { value: 'Color-Treated', en: 'Color-Treated', am: 'ቀለም የተቀባ' },
];

const CONCERN_OPTIONS = [
  { value: 'Deep hydration & barrier repair', en: 'Deep Hydration', am: 'ጥልቅ እርጥበት' },
  { value: 'Fine lines & firming', en: 'Fine Lines & Firming', am: 'የቆዳ መሸብሸብ መከላከያ' },
  { value: 'Brightening & luminous glow', en: 'Luminous Glow', am: 'ብሩህ አንጸባራቂነት' },
  { value: 'Oil & pore balance', en: 'Oil & Pore Balance', am: 'የቅባት ሚዛን' },
  { value: 'Calming redness & sensitivity', en: 'Calm Sensitivity', am: 'ለስሱ ቆዳ ጥበቃ' },
  { value: 'Hair shine & frizz control', en: 'Hair Shine & Smoothness', am: 'የፀጉር ብሩህነት' },
  { value: 'Hair nourishment & repair', en: 'Hair Repair', am: 'የፀጉር ጥገና' },
  { value: 'Breathable everyday makeup', en: 'Everyday Satin Finish', am: 'ዕለታዊ ሜካፕ ውበት' },
];

const BUDGET_OPTIONS: { value: string; maxBudget?: number; en: string; am: string }[] = [
  { value: 'any', en: 'Any Budget (Best Match)', am: 'ማንኛውም ዋጋ (ምርጥ ተስማሚነት)' },
  { value: 'under100', maxBudget: 100, en: 'Up to ETB 100', am: 'እስከ ETB 100' },
  { value: 'under200', maxBudget: 200, en: 'Up to ETB 200', am: 'እስከ ETB 200' },
  { value: 'luxury', maxBudget: undefined, en: 'Luxury Atelier (ETB 150+)', am: 'ከፍተኛ የቅንጦት ምርጫ' },
];

export const AiGuidedQuiz: React.FC<AiGuidedQuizProps> = ({ onSubmit, onCancel }) => {
  const { language } = useTranslation();

  const [step, setStep] = useState(1);
  const [focus, setFocus] = useState<'skin' | 'hair' | 'both'>('both');
  const [skinType, setSkinType] = useState('Combination');
  const [hairType, setHairType] = useState('Dry & Frizzy');
  const [concerns, setConcerns] = useState<string[]>(['Deep hydration & barrier repair', 'Brightening & luminous glow']);
  const [budgetKey, setBudgetKey] = useState('any');
  const [formulaPref, setFormulaPref] = useState('Botanical & cold-pressed actives');

  const toggleConcern = (val: string) => {
    setConcerns((prev) => {
      if (prev.includes(val)) {
        return prev.length > 1 ? prev.filter((c) => c !== val) : prev;
      }
      return prev.length >= 4 ? [...prev.slice(1), val] : [...prev, val];
    });
  };

  const handleFinish = () => {
    const selectedBudget = BUDGET_OPTIONS.find((b) => b.value === budgetKey);
    const focusLabel =
      focus === 'skin' ? 'Skincare' : focus === 'hair' ? 'Hair & Body care' : 'Complete Skincare + Hair care';

    const message =
      language === 'am'
        ? `የመረጥኩት ትኩረት: ${focusLabel}። የቆዳ ዓይነት: ${skinType}፣ የፀጉር ዓይነት: ${hairType}። ዋና ፍላጎቶች: ${concerns.join('፣ ')}። የምርት ምርጫ: ${formulaPref}። በጀት: ${selectedBudget?.am || 'ማንኛውም'}። ለእኔ የሚስማሙ ምርቶችን ከማብራሪያ ጋር ምከሩኝ።`
        : `I completed the guided beauty questionnaire. Focus: ${focusLabel}. Skin type: ${skinType}. Hair type: ${hairType}. Top concerns: ${concerns.join(', ')}. Formula preference: ${formulaPref}. Budget: ${selectedBudget?.en || 'Any'}. Please recommend the best matching products and explain why each fits.`;

    onSubmit({
      message,
      skinType: focus === 'hair' ? undefined : skinType,
      hairType: focus === 'skin' ? undefined : hairType,
      maxBudget: selectedBudget?.maxBudget,
    });
  };

  return (
    <div className="flex flex-col h-full justify-between p-4 sm:p-6 overflow-y-auto">
      <div className="space-y-6 max-w-2xl mx-auto w-full">
        {/* Progress */}
        <div className="space-y-2">
          <div className="flex items-center justify-between text-[11px] font-semibold uppercase tracking-wider text-charcoal-500 dark:text-lumina-400">
            <span>
              {language === 'am' ? `ጥያቄ ${step} ከ ${TOTAL_STEPS}` : `Question ${step} of ${TOTAL_STEPS}`}
            </span>
            <span className="text-roseGold">{Math.round((step / TOTAL_STEPS) * 100)}%</span>
          </div>
          <div className="h-1.5 w-full bg-lumina-200 dark:bg-charcoal-800 rounded-full overflow-hidden">
            <motion.div
              className="h-full bg-gradient-to-r from-roseGold to-lumina-500 rounded-full"
              initial={false}
              animate={{ width: `${(step / TOTAL_STEPS) * 100}%` }}
              transition={{ duration: 0.25 }}
            />
          </div>
        </div>

        <AnimatePresence mode="wait">
          <motion.div
            key={step}
            initial={{ opacity: 0, x: 14 }}
            animate={{ opacity: 1, x: 0 }}
            exit={{ opacity: 0, x: -14 }}
            transition={{ duration: 0.18 }}
            className="space-y-4"
          >
            {step === 1 && (
              <div className="space-y-4">
                <h3 className="font-serif text-xl sm:text-2xl font-semibold text-charcoal-900 dark:text-white">
                  {language === 'am' ? 'ምን ዓይነት ምክር ይፈልጋሉ?' : 'What are you shopping for today?'}
                </h3>
                <div className="grid grid-cols-1 sm:grid-cols-3 gap-3">
                  {[
                    { id: 'skin' as const, en: 'Skincare', am: 'የቆዳ እንክብካቤ', descEn: 'Serums, creams & complexion' },
                    { id: 'hair' as const, en: 'Hair & Body', am: 'የፀጉር እና ሰውነት', descEn: 'Oils, shine & repair' },
                    { id: 'both' as const, en: 'Skin & Hair', am: 'ቆዳ እና ፀጉር', descEn: 'Full personalized ritual' },
                  ].map((opt) => {
                    const active = focus === opt.id;
                    return (
                      <button
                        key={opt.id}
                        type="button"
                        onClick={() => {
                          setFocus(opt.id);
                          setStep(2);
                        }}
                        className={`text-left p-4 rounded-2xl border-2 transition-all space-y-1 ${
                          active
                            ? 'border-roseGold bg-roseGold/10'
                            : 'border-lumina-200 dark:border-white/10 hover:border-roseGold/50 bg-lumina-50/50 dark:bg-charcoal-800/50'
                        }`}
                      >
                        <div className="flex items-center justify-between">
                          <span className="font-serif text-base font-semibold text-charcoal-900 dark:text-white">
                            {language === 'am' ? opt.am : opt.en}
                          </span>
                          {active && <Check className="w-4 h-4 text-roseGold" />}
                        </div>
                        <p className="text-xs text-charcoal-500 dark:text-lumina-400">{opt.descEn}</p>
                      </button>
                    );
                  })}
                </div>
              </div>
            )}

            {step === 2 && (
              <div className="space-y-5">
                <h3 className="font-serif text-xl sm:text-2xl font-semibold text-charcoal-900 dark:text-white">
                  {language === 'am' ? 'የቆዳ እና የፀጉርዎን ዓይነት ይምረጡ' : 'Your skin & hair profile'}
                </h3>

                {focus !== 'hair' && (
                  <div className="space-y-2">
                    <label className="text-[11px] font-bold uppercase tracking-wider text-charcoal-500 dark:text-lumina-400">
                      {language === 'am' ? 'የቆዳ ዓይነት' : 'Skin Type'}
                    </label>
                    <div className="flex flex-wrap gap-2">
                      {SKIN_OPTIONS.map((opt) => (
                        <button
                          key={opt.value}
                          type="button"
                          onClick={() => setSkinType(opt.value)}
                          className={`px-3.5 py-2 rounded-full text-xs font-semibold border transition-all ${
                            skinType === opt.value
                              ? 'border-roseGold bg-roseGold text-white'
                              : 'border-lumina-200 dark:border-white/10 text-charcoal-700 dark:text-lumina-200 hover:border-roseGold'
                          }`}
                        >
                          {language === 'am' ? opt.am : opt.en}
                        </button>
                      ))}
                    </div>
                  </div>
                )}

                {focus !== 'skin' && (
                  <div className="space-y-2">
                    <label className="text-[11px] font-bold uppercase tracking-wider text-charcoal-500 dark:text-lumina-400">
                      {language === 'am' ? 'የፀጉር ዓይነት' : 'Hair Texture'}
                    </label>
                    <div className="flex flex-wrap gap-2">
                      {HAIR_OPTIONS.map((opt) => (
                        <button
                          key={opt.value}
                          type="button"
                          onClick={() => setHairType(opt.value)}
                          className={`px-3.5 py-2 rounded-full text-xs font-semibold border transition-all ${
                            hairType === opt.value
                              ? 'border-roseGold bg-roseGold text-white'
                              : 'border-lumina-200 dark:border-white/10 text-charcoal-700 dark:text-lumina-200 hover:border-roseGold'
                          }`}
                        >
                          {language === 'am' ? opt.am : opt.en}
                        </button>
                      ))}
                    </div>
                  </div>
                )}
              </div>
            )}

            {step === 3 && (
              <div className="space-y-4">
                <div>
                  <h3 className="font-serif text-xl sm:text-2xl font-semibold text-charcoal-900 dark:text-white">
                    {language === 'am' ? 'ዋና ፍላጎቶችዎ ምንድን ናቸው?' : 'What concerns should we target?'}
                  </h3>
                  <p className="text-xs text-charcoal-500 dark:text-lumina-400 mt-0.5">
                    {language === 'am' ? 'እስከ 4 ይምረጡ' : 'Pick up to 4 priorities'}
                  </p>
                </div>
                <div className="grid grid-cols-1 sm:grid-cols-2 gap-2.5">
                  {CONCERN_OPTIONS.map((c) => {
                    const selected = concerns.includes(c.value);
                    return (
                      <button
                        key={c.value}
                        type="button"
                        onClick={() => toggleConcern(c.value)}
                        className={`flex items-center justify-between px-3.5 py-2.5 rounded-xl border text-left text-xs font-medium transition-all ${
                          selected
                            ? 'border-roseGold bg-roseGold/10 text-charcoal-900 dark:text-white font-semibold'
                            : 'border-lumina-200 dark:border-white/10 text-charcoal-700 dark:text-lumina-300 hover:border-roseGold/50'
                        }`}
                      >
                        <span>{language === 'am' ? c.am : c.en}</span>
                        <span
                          className={`w-4 h-4 rounded-full flex items-center justify-center border ${
                            selected ? 'bg-roseGold border-roseGold text-white' : 'border-charcoal-300 dark:border-white/20'
                          }`}
                        >
                          {selected && <Check className="w-2.5 h-2.5" />}
                        </span>
                      </button>
                    );
                  })}
                </div>
              </div>
            )}

            {step === 4 && (
              <div className="space-y-5">
                <h3 className="font-serif text-xl sm:text-2xl font-semibold text-charcoal-900 dark:text-white">
                  {language === 'am' ? 'ምርጫ እና በጀት' : 'Formula style & budget'}
                </h3>

                <div className="space-y-2">
                  <label className="text-[11px] font-bold uppercase tracking-wider text-charcoal-500 dark:text-lumina-400">
                    {language === 'am' ? 'የንጥረ ነገር ምርጫ' : 'Formula Preference'}
                  </label>
                  <div className="flex flex-wrap gap-2">
                    {[
                      'Botanical & cold-pressed actives',
                      'Clinical peptides & ceramides',
                      'Weightless & fast-absorbing',
                      'Clean & gentle for sensitive skin',
                    ].map((pref) => (
                      <button
                        key={pref}
                        type="button"
                        onClick={() => setFormulaPref(pref)}
                        className={`px-3 py-1.5 rounded-full text-xs font-medium border transition-all ${
                          formulaPref === pref
                            ? 'border-roseGold bg-roseGold text-white'
                            : 'border-lumina-200 dark:border-white/10 text-charcoal-700 dark:text-lumina-200 hover:border-roseGold'
                        }`}
                      >
                        {pref}
                      </button>
                    ))}
                  </div>
                </div>

                <div className="space-y-2">
                  <label className="text-[11px] font-bold uppercase tracking-wider text-charcoal-500 dark:text-lumina-400">
                    {language === 'am' ? 'የበጀት ክልል (ETB)' : 'Budget Range (ETB)'}
                  </label>
                  <div className="grid grid-cols-2 gap-2">
                    {BUDGET_OPTIONS.map((b) => (
                      <button
                        key={b.value}
                        type="button"
                        onClick={() => setBudgetKey(b.value)}
                        className={`px-3 py-2.5 rounded-xl border text-left text-xs font-medium transition-all ${
                          budgetKey === b.value
                            ? 'border-roseGold bg-roseGold/10 text-roseGold font-semibold'
                            : 'border-lumina-200 dark:border-white/10 text-charcoal-700 dark:text-lumina-200 hover:border-roseGold/50'
                        }`}
                      >
                        {language === 'am' ? b.am : b.en}
                      </button>
                    ))}
                  </div>
                </div>
              </div>
            )}
          </motion.div>
        </AnimatePresence>
      </div>

      {/* Footer Actions */}
      <div className="flex items-center justify-between pt-6 mt-6 border-t border-lumina-200 dark:border-white/10 max-w-2xl mx-auto w-full">
        <button
          type="button"
          onClick={() => (step === 1 && onCancel ? onCancel() : setStep((s) => Math.max(1, s - 1)))}
          className="px-4 py-2 rounded-full border border-lumina-300 dark:border-white/15 text-xs font-semibold uppercase tracking-wider text-charcoal-700 dark:text-lumina-200 hover:border-roseGold transition-colors flex items-center gap-1.5"
        >
          <ArrowLeft className="w-3.5 h-3.5" />
          <span>{step === 1 ? (language === 'am' ? 'ወደ ውይይት' : 'Back to Chat') : language === 'am' ? 'ተመለስ' : 'Back'}</span>
        </button>

        {step < TOTAL_STEPS ? (
          <button
            type="button"
            onClick={() => setStep((s) => Math.min(TOTAL_STEPS, s + 1))}
            className="px-6 py-2.5 rounded-full bg-charcoal-900 dark:bg-lumina-100 text-white dark:text-charcoal-900 text-xs font-semibold uppercase tracking-widest hover:bg-roseGold dark:hover:bg-roseGold dark:hover:text-white transition-all flex items-center gap-1.5"
          >
            <span>{language === 'am' ? 'ቀጥል' : 'Next'}</span>
            <ArrowRight className="w-3.5 h-3.5" />
          </button>
        ) : (
          <button
            type="button"
            onClick={handleFinish}
            className="px-6 py-2.5 rounded-full bg-roseGold text-white text-xs font-semibold uppercase tracking-widest hover:bg-roseGold-dark transition-all shadow-md flex items-center gap-1.5"
          >
            <Sparkles className="w-3.5 h-3.5" />
            <span>{language === 'am' ? 'ምክሮችን አሳይ' : 'Get AI Picks'}</span>
          </button>
        )}
      </div>
    </div>
  );
};
