import React, { useMemo, useRef, useState } from 'react';
import { shouldRotateRequestId } from '@/utils/requestId';
import { useQuery, useMutation, useQueryClient } from '@tanstack/react-query';
import { useDispatch } from 'react-redux';
import {
  fetchProducts,
  createInStoreSale,
  fetchInStoreSales,
  validateCoupon,
} from '@/api/queries';
import { Product, ProductVariant, Order } from '@/types';
import { formatPrice } from '@/utils/cn';
import { showToast } from '@/store/slices/toastSlice';
import { useTranslation } from '@/i18n/translations';
import { NumberInput } from '@/components/common/NumberInput';
import {
  Search,
  Plus,
  Minus,
  Trash2,
  ShoppingBag,
  Receipt,
  CreditCard,
  Banknote,
  Smartphone,
  CheckCircle2,
  Package,
  Tag,
  X,
} from 'lucide-react';

interface PosCartItem {
  key: string;
  productId: number;
  productVariantId?: number;
  name: string;
  variantName?: string;
  sku: string;
  unitPrice: number;
  originalUnitPrice: number;
  quantity: number;
  maxStock: number;
  imageUrl?: string;
}

export const SalesPosPage: React.FC = () => {
  const dispatch = useDispatch();
  const { t } = useTranslation();
  const queryClient = useQueryClient();

  const [search, setSearch] = useState('');
  const [cart, setCart] = useState<PosCartItem[]>([]);
  const [selectedVariantByProduct, setSelectedVariantByProduct] = useState<Record<number, number>>({});
  const [customerName, setCustomerName] = useState('');
  const [customerPhone, setCustomerPhone] = useState('');
  const [paymentMethod, setPaymentMethod] = useState<'Cash' | 'Card' | 'MobileTransfer'>('Cash');
  const [mobileProvider, setMobileProvider] = useState<'CBE' | 'TeleBirr' | 'Other'>('CBE');
  const [customMobileProvider, setCustomMobileProvider] = useState('');
  const [couponCode, setCouponCode] = useState('');
  const [discountAmount, setDiscountAmount] = useState(0);
  const [appliedCoupon, setAppliedCoupon] = useState<string | undefined>(undefined);
  const [notes, setNotes] = useState('');
  const [lastReceipt, setLastReceipt] = useState<Order | null>(null);
  const [isConfirmModalOpen, setIsConfirmModalOpen] = useState(false);
  const isSubmittingRef = useRef(false);
  const clientRequestIdRef = useRef<string>(crypto.randomUUID());

  const { data: productsData, isLoading } = useQuery({
    queryKey: ['sales-products', search],
    queryFn: () => fetchProducts({ search: search || undefined, pageSize: 100 }),
  });

  const { data: recentSalesData } = useQuery({
    queryKey: ['in-store-sales'],
    queryFn: () => fetchInStoreSales(1, 10),
  });

  const products = productsData?.items || [];
  const recentSales = recentSalesData?.items || [];

  const subTotal = useMemo(
    () => cart.reduce((sum, item) => sum + item.unitPrice * item.quantity, 0),
    [cart]
  );
  const totalAmount = Math.max(0, subTotal - discountAmount);

  const saleMutation = useMutation({
    mutationFn: createInStoreSale,
    onSuccess: (order) => {
      setLastReceipt(order);
      setCart([]);
      setCustomerName('');
      setCustomerPhone('');
      setCouponCode('');
      setDiscountAmount(0);
      setAppliedCoupon(undefined);
      setNotes('');
      queryClient.invalidateQueries({ queryKey: ['sales-products'] });
      queryClient.invalidateQueries({ queryKey: ['in-store-sales'] });
      queryClient.invalidateQueries({ queryKey: ['admin-inventory-overview'] });
      dispatch(
        showToast({
          message: `${t('pos.toastRecorded')}: ${order.orderNumber} (${formatPrice(order.totalAmount)})`,
          type: 'success',
        })
      );
    },
    onError: (err: any) => {
      dispatch(
        showToast({
          message: err.response?.data?.message || t('pos.toastFailed'),
          type: 'error',
        })
      );
    },
  });

  const getActiveVariant = (product: Product): ProductVariant | undefined => {
    const active = (product.variants || []).filter((v) => v.isActive);
    if (active.length === 0) return undefined;
    const chosenId = selectedVariantByProduct[product.id];
    return active.find((v) => v.id === chosenId) || active[0];
  };

  const addToCart = (product: Product) => {
    const variant = getActiveVariant(product);
    const maxStock = variant ? variant.stockQuantity : product.stockQuantity;
    if (maxStock <= 0) {
      dispatch(showToast({ message: `${product.name} ${t('pos.toastOutOfStock')}`, type: 'error' }));
      return;
    }

    const key = `${product.id}-${variant?.id ?? 'base'}`;
    const unitPrice = variant ? variant.price : product.price;
    const sku = variant ? variant.sku : product.sku;
    const primaryImage =
      product.images.find((i) => i.isPrimary)?.imageUrl || product.images[0]?.imageUrl;

    setCart((prev) => {
      const existing = prev.find((i) => i.key === key);
      if (existing) {
        if (existing.quantity >= maxStock) {
          dispatch(showToast({ message: t('pos.toastOnlyUnits').replace('{n}', String(maxStock)), type: 'info' }));
          return prev;
        }
        return prev.map((i) => (i.key === key ? { ...i, quantity: i.quantity + 1 } : i));
      }
      return [
        ...prev,
        {
          key,
          productId: product.id,
          productVariantId: variant?.id,
          name: product.name,
          variantName: variant?.variantName,
          sku,
          unitPrice,
          originalUnitPrice: unitPrice,
          quantity: 1,
          maxStock,
          imageUrl: primaryImage,
        },
      ];
    });
  };

  const updateCartQty = (key: string, delta: number) => {
    setCart((prev) =>
      prev
        .map((item) => {
          if (item.key !== key) return item;
          const nextQty = item.quantity + delta;
          if (nextQty <= 0) return null;
          if (nextQty > item.maxStock) {
            dispatch(showToast({ message: t('pos.toastMaxStock').replace('{n}', String(item.maxStock)), type: 'info' }));
            return item;
          }
          return { ...item, quantity: nextQty };
        })
        .filter(Boolean) as PosCartItem[]
    );
  };

  const updateCartPrice = (key: string, nextPrice: number) => {
    const sanitized = Number.isFinite(nextPrice) && nextPrice >= 0 ? nextPrice : 0;
    setCart((prev) =>
      prev.map((item) => (item.key === key ? { ...item, unitPrice: sanitized } : item))
    );
  };

  const handleApplyCoupon = async () => {
    if (!couponCode.trim() || subTotal <= 0) return;
    try {
      const res = await validateCoupon(couponCode.trim(), subTotal);
      if (res.isValid) {
        setDiscountAmount(res.discountAmount);
        setAppliedCoupon(res.code || couponCode.trim().toUpperCase());
        dispatch(showToast({ message: t('pos.toastPromoApplied').replace('{code}', res.code ?? ''), type: 'success' }));
      } else {
        setDiscountAmount(0);
        setAppliedCoupon(undefined);
        dispatch(showToast({ message: res.message || 'Invalid promo code.', type: 'error' }));
      }
    } catch {
      dispatch(showToast({ message: t('pos.toastPromoError'), type: 'error' }));
    }
  };

  const handleCheckout = (e: React.FormEvent) => {
    e.preventDefault();
    if (cart.length === 0) return;
    setIsConfirmModalOpen(true);
  };

  const resolvedPaymentMethod =
    paymentMethod === 'MobileTransfer'
      ? mobileProvider === 'Other'
        ? customMobileProvider.trim()
          ? `Mobile (${customMobileProvider.trim()})`
          : 'Mobile (Other)'
        : `Mobile (${mobileProvider})`
      : paymentMethod;

  const handleConfirmSale = () => {
    if (cart.length === 0 || isSubmittingRef.current || saleMutation.isPending) return;
    isSubmittingRef.current = true;
    saleMutation.mutate(
      {
        customerName: customerName.trim() || undefined,
        customerPhone: customerPhone.trim() || undefined,
        paymentMethod: resolvedPaymentMethod,
        couponCode: appliedCoupon,
        notes: notes.trim() || undefined,
        clientRequestId: clientRequestIdRef.current,
        items: cart.map((c) => ({
          productId: c.productId,
          productVariantId: c.productVariantId,
          quantity: c.quantity,
          customUnitPrice: c.unitPrice !== c.originalUnitPrice ? c.unitPrice : undefined,
        })),
      },
      {
        onSuccess: () => {
          clientRequestIdRef.current = crypto.randomUUID();
          setIsConfirmModalOpen(false);
        },
        onError: (err: any) => {
          if (shouldRotateRequestId(err)) clientRequestIdRef.current = crypto.randomUUID();
        },
        onSettled: () => {
          isSubmittingRef.current = false;
        },
      }
    );
  };

  return (
    <div className="space-y-8">
      <div>
        <span className="text-[10px] tracking-[0.2em] uppercase font-bold text-emerald-600 dark:text-emerald-400">
          {t('pos.eyebrow')}
        </span>
        <h1 className="font-serif text-2xl font-bold text-slate-900 dark:text-white mt-0.5">
          {t('pos.title')}
        </h1>
        <p className="text-xs text-slate-500 dark:text-slate-400 mt-0.5">
          {t('pos.subtitle')}
        </p>
      </div>

      {lastReceipt && (
        <div className="p-4 sm:p-5 bg-emerald-500/10 border border-emerald-500/25 rounded-2xl flex flex-col sm:flex-row sm:items-center justify-between gap-3">
          <div className="flex items-start gap-3">
            <CheckCircle2 className="w-5 h-5 text-emerald-600 dark:text-emerald-400 shrink-0 mt-0.5" />
            <div>
              <p className="text-sm font-bold text-slate-900 dark:text-white">
                {t('pos.saleRecorded')} <span className="font-mono">{lastReceipt.orderNumber}</span>
              </p>
              <p className="text-xs text-slate-600 dark:text-slate-300">
                {t('pos.total')}: <strong>{formatPrice(lastReceipt.totalAmount)}</strong> • {t('pos.paidWith')}{' '}
                {lastReceipt.paymentMethod} • {lastReceipt.items.reduce((s, i) => s + i.quantity, 0)} {t('pos.items')}
              </p>
            </div>
          </div>
          <button
            onClick={() => setLastReceipt(null)}
            className="text-xs font-semibold text-emerald-700 dark:text-emerald-400 hover:underline self-end sm:self-center"
          >
            {t('pos.dismiss')}
          </button>
        </div>
      )}

      <div className="grid grid-cols-1 lg:grid-cols-3 gap-6">
        {/* Product Price List & Picker */}
        <div className="lg:col-span-2 space-y-4">
          <div className="relative">
            <Search className="w-4 h-4 text-slate-400 absolute left-3.5 top-1/2 -translate-y-1/2" />
            <input
              type="text"
              value={search}
              onChange={(e) => setSearch(e.target.value)}
              placeholder={t('pos.searchPlaceholder')}
              className="w-full pl-10 pr-4 py-2.5 bg-white dark:bg-[#141418] border border-slate-200 dark:border-white/10 rounded-xl text-sm text-slate-900 dark:text-white focus:outline-none focus:ring-2 focus:ring-emerald-500/40"
            />
          </div>

          {isLoading ? (
            <div className="grid grid-cols-1 sm:grid-cols-2 gap-4">
              {[1, 2, 3, 4].map((n) => (
                <div
                  key={n}
                  className="h-32 rounded-2xl bg-white dark:bg-[#141418] border border-slate-200/80 dark:border-white/10 animate-pulse"
                />
              ))}
            </div>
          ) : products.length === 0 ? (
            <div className="p-10 text-center bg-white dark:bg-[#141418] rounded-2xl border border-slate-200 dark:border-white/10">
              <Package className="w-8 h-8 text-slate-400 mx-auto mb-2" />
              <p className="text-sm text-slate-500">{t('pos.noProducts')}</p>
            </div>
          ) : (
            <div className="grid grid-cols-1 sm:grid-cols-2 gap-4">
              {products.map((product) => {
                const activeVariant = getActiveVariant(product);
                const displayPrice = activeVariant ? activeVariant.price : product.price;
                const displayStock = activeVariant ? activeVariant.stockQuantity : product.stockQuantity;
                const displaySku = activeVariant ? activeVariant.sku : product.sku;
                const imgUrl =
                  product.images.find((i) => i.isPrimary)?.imageUrl ||
                  product.images[0]?.imageUrl ||
                  'https://images.unsplash.com/photo-1522337360788-8b13dee7a37e?w=120';

                return (
                  <div
                    key={product.id}
                    className="bg-white dark:bg-[#141418] border border-slate-200/80 dark:border-white/10 rounded-2xl p-4 flex flex-col justify-between gap-3 shadow-xs hover:border-emerald-500/40 transition-colors"
                  >
                    <div className="flex gap-3">
                      <img
                        src={imgUrl}
                        alt={product.name}
                        className="w-16 h-16 rounded-xl object-cover bg-slate-100 dark:bg-white/5 shrink-0"
                      />
                      <div className="min-w-0 flex-1">
                        <p className="text-[10px] font-mono uppercase text-slate-400 truncate">
                          {displaySku} • {product.categoryName}
                        </p>
                        <h3 className="text-sm font-semibold text-slate-900 dark:text-white truncate">
                          {product.name}
                        </h3>
                        <div className="flex items-center justify-between mt-1">
                          <span className="text-base font-bold text-emerald-600 dark:text-emerald-400">
                            {formatPrice(displayPrice)}
                          </span>
                          <span
                            className={`text-[10px] font-bold px-2 py-0.5 rounded-full ${
                              displayStock <= 0
                                ? 'bg-red-500/10 text-red-500'
                                : displayStock <= product.lowStockThreshold
                                  ? 'bg-amber-500/10 text-amber-600 dark:text-amber-400'
                                  : 'bg-emerald-500/10 text-emerald-600 dark:text-emerald-400'
                            }`}
                          >
                            {displayStock} {t('pos.inStock')}
                          </span>
                        </div>
                      </div>
                    </div>

                    {product.variants && product.variants.some((v) => v.isActive) && (
                      <select
                        value={activeVariant?.id}
                        onChange={(e) =>
                          setSelectedVariantByProduct((prev) => ({
                            ...prev,
                            [product.id]: Number(e.target.value),
                          }))
                        }
                        className="w-full px-3 py-1.5 text-xs bg-slate-50 dark:bg-[#1C1C22] border border-slate-200 dark:border-white/10 rounded-lg text-slate-800 dark:text-slate-200"
                      >
                        {product.variants.filter((v) => v.isActive).map((v) => (
                          <option key={v.id} value={v.id}>
                            {v.variantName} — {formatPrice(v.price)} ({v.stockQuantity} {t('pos.left')})
                          </option>
                        ))}
                      </select>
                    )}

                    <button
                      type="button"
                      disabled={displayStock <= 0}
                      onClick={() => addToCart(product)}
                      className="w-full py-2 px-3 bg-slate-900 dark:bg-white text-white dark:text-slate-900 hover:bg-emerald-600 dark:hover:bg-emerald-500 dark:hover:text-white disabled:opacity-40 disabled:cursor-not-allowed rounded-xl text-xs font-semibold flex items-center justify-center gap-1.5 transition-colors"
                    >
                      <Plus className="w-3.5 h-3.5" />
                      <span>{t('pos.addToSale')}</span>
                    </button>
                  </div>
                );
              })}
            </div>
          )}
        </div>

        {/* In-Store Sale Cart / Register */}
        <div
          id="pos-register"
          className="bg-white dark:bg-[#141418] border border-slate-200/80 dark:border-white/10 rounded-2xl p-5 flex flex-col justify-between h-fit lg:sticky lg:top-24 shadow-sm"
        >
          <form onSubmit={handleCheckout} className="space-y-4">
            <div className="flex items-center justify-between border-b border-slate-100 dark:border-white/10 pb-3">
              <div className="flex items-center gap-2">
                <ShoppingBag className="w-4 h-4 text-emerald-600 dark:text-emerald-400" />
                <h2 className="font-serif text-lg font-bold text-slate-900 dark:text-white">
                  {t('pos.currentSale')}
                </h2>
              </div>
              <span className="text-xs font-semibold text-slate-500">
                {cart.reduce((s, i) => s + i.quantity, 0)} {t('pos.items')}
              </span>
            </div>

            {cart.length === 0 ? (
              <p className="text-xs text-slate-400 text-center py-8">
                {t('pos.emptySale')}
              </p>
            ) : (
              <div className="space-y-2.5 max-h-64 overflow-y-auto pr-1">
                {cart.map((item) => (
                  <div
                    key={item.key}
                    className="p-2.5 rounded-xl bg-slate-50 dark:bg-[#1C1C22] flex items-center justify-between gap-2"
                  >
                    <div className="min-w-0 flex-1">
                      <p className="text-xs font-semibold text-slate-900 dark:text-white truncate">
                        {item.name}
                      </p>
                      {item.variantName && (
                        <p className="text-[10px] text-slate-500 truncate">{item.variantName}</p>
                      )}
                      <div className="flex items-center gap-1.5 mt-1">
                        <label className="text-[10px] text-slate-400">{t('pos.unitPrice')}</label>
                        <NumberInput
                          min={0}
                          step="0.01"
                          value={item.unitPrice}
                          onValueChange={(n) => updateCartPrice(item.key, n)}
                          className="w-24 px-2 py-0.5 text-[11px] font-semibold bg-white dark:bg-[#141418] border border-slate-200 dark:border-white/10 rounded-lg text-slate-900 dark:text-white focus:outline-none focus:ring-1 focus:ring-emerald-500"
                        />
                      </div>
                      <p className="text-[11px] font-bold text-emerald-600 dark:text-emerald-400 mt-1">
                        {t('pos.lineTotal')} {formatPrice(item.unitPrice * item.quantity)}
                      </p>
                    </div>
                    <div className="flex items-center gap-1">
                      <button
                        type="button"
                        onClick={() => updateCartQty(item.key, -1)}
                        className="p-1 rounded-lg bg-white dark:bg-[#141418] border border-slate-200 dark:border-white/10 text-slate-600 dark:text-slate-300"
                      >
                        <Minus className="w-3 h-3" />
                      </button>
                      <span className="w-6 text-center text-xs font-bold">{item.quantity}</span>
                      <button
                        type="button"
                        onClick={() => updateCartQty(item.key, 1)}
                        className="p-1 rounded-lg bg-white dark:bg-[#141418] border border-slate-200 dark:border-white/10 text-slate-600 dark:text-slate-300"
                      >
                        <Plus className="w-3 h-3" />
                      </button>
                      <button
                        type="button"
                        onClick={() => setCart((prev) => prev.filter((i) => i.key !== item.key))}
                        className="p-1 text-slate-400 hover:text-red-500 ml-1"
                      >
                        <Trash2 className="w-3.5 h-3.5" />
                      </button>
                    </div>
                  </div>
                ))}
              </div>
            )}

            <div className="space-y-2.5 pt-2 border-t border-slate-100 dark:border-white/10">
              <div className="grid grid-cols-2 gap-2">
                <input
                  type="text"
                  maxLength={100}
                  value={customerName}
                  onChange={(e) => setCustomerName(e.target.value)}
                  placeholder={t('pos.buyerPlaceholder')}
                  className="px-3 py-2 text-xs bg-slate-50 dark:bg-[#1C1C22] border border-slate-200 dark:border-white/10 rounded-xl"
                />
                <input
                  type="text"
                  maxLength={30}
                  value={customerPhone}
                  onChange={(e) => setCustomerPhone(e.target.value)}
                  placeholder={t('pos.phonePlaceholder')}
                  className="px-3 py-2 text-xs bg-slate-50 dark:bg-[#1C1C22] border border-slate-200 dark:border-white/10 rounded-xl"
                />
              </div>

              <div>
                <label className="block text-[10px] font-bold uppercase tracking-wider text-slate-400 mb-1.5">
                  {t('pos.paymentMethod')}
                </label>
                <div className="grid grid-cols-3 gap-1.5">
                  {[
                    { id: 'Cash', label: t('pos.cash'), icon: Banknote },
                    { id: 'Card', label: t('pos.card'), icon: CreditCard },
                    { id: 'MobileTransfer', label: t('pos.mobile'), icon: Smartphone },
                  ].map((pm) => {
                    const Icon = pm.icon;
                    const active = paymentMethod === pm.id;
                    return (
                      <button
                        key={pm.id}
                        type="button"
                        onClick={() => setPaymentMethod(pm.id as any)}
                        className={`py-2 px-2 rounded-xl border text-xs font-semibold flex items-center justify-center gap-1 transition-colors ${
                          active
                            ? 'bg-emerald-600 text-white border-emerald-600'
                            : 'bg-slate-50 dark:bg-[#1C1C22] border-slate-200 dark:border-white/10 text-slate-600 dark:text-slate-300'
                        }`}
                      >
                        <Icon className="w-3.5 h-3.5" />
                        <span>{pm.label}</span>
                      </button>
                    );
                  })}
                </div>

                {paymentMethod === 'MobileTransfer' && (
                  <div className="mt-2 p-2.5 rounded-xl bg-slate-50 dark:bg-[#1C1C22] border border-slate-200 dark:border-white/10 space-y-2 animate-in fade-in duration-150">
                    <p className="text-[10px] font-bold uppercase tracking-wider text-slate-400">
                      {t('pos.selectProvider')}
                    </p>
                    <div className="grid grid-cols-3 gap-1.5">
                      {(['CBE', 'TeleBirr', 'Other'] as const).map((provider) => (
                        <button
                          key={provider}
                          type="button"
                          onClick={() => setMobileProvider(provider)}
                          className={`py-1.5 px-2 rounded-lg border text-[11px] font-semibold transition-colors ${
                            mobileProvider === provider
                              ? 'bg-emerald-600 text-white border-emerald-600'
                              : 'bg-white dark:bg-[#141418] border-slate-200 dark:border-white/10 text-slate-600 dark:text-slate-300 hover:border-emerald-500/50'
                          }`}
                        >
                          {provider === 'Other' ? t('pos.other') : provider}
                        </button>
                      ))}
                    </div>
                    {mobileProvider === 'Other' && (
                      <input
                        type="text"
                        value={customMobileProvider}
                        onChange={(e) => setCustomMobileProvider(e.target.value)}
                        placeholder={t('pos.providerPlaceholder')}
                        className="w-full px-3 py-1.5 text-xs bg-white dark:bg-[#141418] border border-slate-200 dark:border-white/10 rounded-lg focus:outline-none focus:ring-1 focus:ring-emerald-500"
                      />
                    )}
                  </div>
                )}
              </div>

              <div className="flex gap-1.5">
                <div className="relative flex-1">
                  <Tag className="w-3.5 h-3.5 text-slate-400 absolute left-3 top-1/2 -translate-y-1/2" />
                  <input
                    type="text"
                    value={couponCode}
                    onChange={(e) => setCouponCode(e.target.value)}
                    placeholder={t('pos.promoPlaceholder')}
                    className="w-full pl-8 pr-3 py-2 text-xs bg-slate-50 dark:bg-[#1C1C22] border border-slate-200 dark:border-white/10 rounded-xl"
                  />
                </div>
                <button
                  type="button"
                  onClick={handleApplyCoupon}
                  className="px-3 py-2 text-xs font-semibold rounded-xl border border-slate-200 dark:border-white/10 hover:bg-slate-100 dark:hover:bg-white/5"
                >
                  {t('pos.apply')}
                </button>
              </div>

              <input
                type="text"
                value={notes}
                onChange={(e) => setNotes(e.target.value)}
                placeholder={t('pos.notePlaceholder')}
                className="w-full px-3 py-2 text-xs bg-slate-50 dark:bg-[#1C1C22] border border-slate-200 dark:border-white/10 rounded-xl"
              />
            </div>

            <div className="space-y-1.5 pt-3 border-t border-slate-100 dark:border-white/10 text-xs">
              <div className="flex justify-between text-slate-500">
                <span>{t('pos.subtotal')}</span>
                <span>{formatPrice(subTotal)}</span>
              </div>
              {discountAmount > 0 && (
                <div className="flex justify-between text-emerald-600 dark:text-emerald-400">
                  <span>{t('pos.discount')} ({appliedCoupon})</span>
                  <span>-{formatPrice(discountAmount)}</span>
                </div>
              )}
              <div className="flex justify-between text-base font-bold text-slate-900 dark:text-white pt-1">
                <span>{t('pos.total')}</span>
                <span>{formatPrice(totalAmount)}</span>
              </div>
            </div>

            <button
              type="submit"
              disabled={cart.length === 0 || saleMutation.isPending}
              className="w-full py-3 bg-emerald-600 hover:bg-emerald-700 disabled:opacity-40 text-white rounded-xl text-xs font-bold uppercase tracking-wider transition-colors shadow-sm"
            >
              {saleMutation.isPending ? t('pos.recording') : t('pos.completeSale')}
            </button>
          </form>
        </div>
      </div>

      {/* Recent In-Store Sales */}
      <div className="bg-white dark:bg-[#141418] border border-slate-200/80 dark:border-white/10 rounded-2xl overflow-hidden shadow-xs">
        <div className="px-5 py-4 border-b border-slate-100 dark:border-white/10 flex items-center gap-2">
          <Receipt className="w-4 h-4 text-emerald-600 dark:text-emerald-400" />
          <h2 className="font-serif text-base font-bold text-slate-900 dark:text-white">
            {t('pos.recentSales')}
          </h2>
        </div>
        {/* Mobile Card View for Recent In-Store Sales */}
        <div className="md:hidden divide-y divide-slate-100 dark:divide-white/5">
          {recentSales.length === 0 ? (
            <p className="py-8 text-center text-xs text-slate-400">{t('pos.noSales')}</p>
          ) : (
            recentSales.map((sale) => (
              <div key={sale.id} className="p-4 space-y-1.5 text-xs">
                <div className="flex items-center justify-between">
                  <span className="font-mono font-bold text-slate-900 dark:text-white">
                    {sale.orderNumber}
                  </span>
                  <span className="font-bold text-emerald-600 dark:text-emerald-400">
                    {formatPrice(sale.totalAmount)}
                  </span>
                </div>
                <div className="flex items-center justify-between text-[11px] text-slate-500">
                  <span>{sale.customerName}</span>
                  <span className="px-2 py-0.5 rounded-full bg-slate-100 dark:bg-white/10 text-[10px] font-semibold">
                    {sale.paymentMethod}
                  </span>
                </div>
                <p className="text-[11px] text-slate-500 line-clamp-2">
                  {sale.items.map((i) => `${i.productName} ×${i.quantity}`).join(', ')}
                </p>
              </div>
            ))
          )}
        </div>

        <div className="hidden md:block overflow-x-auto">
          <table className="w-full text-left border-collapse text-xs">
            <thead>
              <tr className="border-b border-slate-100 dark:border-white/10 text-[10px] uppercase tracking-wider text-slate-400">
                <th className="py-3 px-4">{t('pos.colSale')}</th>
                <th className="py-3 px-4">{t('pos.colBuyer')}</th>
                <th className="py-3 px-4">{t('pos.colItems')}</th>
                <th className="py-3 px-4">{t('pos.colPayment')}</th>
                <th className="py-3 px-4">{t('pos.colRecordedBy')}</th>
                <th className="py-3 px-4 text-right">{t('pos.total')}</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-slate-100 dark:divide-white/5">
              {recentSales.length === 0 ? (
                <tr>
                  <td colSpan={6} className="py-8 text-center text-slate-400">
                    {t('pos.noSales')}
                  </td>
                </tr>
              ) : (
                recentSales.map((sale) => (
                  <tr key={sale.id} className="hover:bg-slate-50/70 dark:hover:bg-white/[0.02]">
                    <td className="py-3 px-4 font-mono font-bold text-slate-900 dark:text-white">
                      {sale.orderNumber}
                    </td>
                    <td className="py-3 px-4 text-slate-700 dark:text-slate-300">
                      {sale.customerName}
                    </td>
                    <td className="py-3 px-4 text-slate-500">
                      {sale.items.map((i) => `${i.productName} ×${i.quantity}`).join(', ')}
                    </td>
                    <td className="py-3 px-4">
                      <span className="px-2 py-0.5 rounded-full bg-slate-100 dark:bg-white/10 text-[10px] font-semibold">
                        {sale.paymentMethod}
                      </span>
                    </td>
                    <td className="py-3 px-4 text-slate-500">{sale.recordedByName || t('pos.staff')}</td>
                    <td className="py-3 px-4 text-right font-bold text-emerald-600 dark:text-emerald-400">
                      {formatPrice(sale.totalAmount)}
                    </td>
                  </tr>
                ))
              )}
            </tbody>
          </table>
        </div>
      </div>

      {/* Floating Mobile Quick-Jump Sale Bar */}
      {cart.length > 0 && (
        <div className="lg:hidden fixed bottom-[70px] inset-x-3 z-30">
          <button
            type="button"
            onClick={() =>
              document.getElementById('pos-register')?.scrollIntoView({ behavior: 'smooth' })
            }
            className="w-full py-3 px-4 rounded-2xl bg-emerald-600 text-white shadow-xl flex items-center justify-between text-xs font-bold"
          >
            <span className="flex items-center gap-2">
              <ShoppingBag className="w-4 h-4" />
              <span>{cart.reduce((s, i) => s + i.quantity, 0)} {t('pos.itemsInSale')}</span>
            </span>
            <span>{formatPrice(totalAmount)} • {t('pos.goToRegister')}</span>
          </button>
        </div>
      )}

      {/* Confirm In-Store Sale Modal */}
      {isConfirmModalOpen && (
        <div className="fixed inset-0 z-50 flex items-center justify-center p-4">
          <div
            className="fixed inset-0 bg-black/60 backdrop-blur-sm"
            onClick={() => !saleMutation.isPending && setIsConfirmModalOpen(false)}
          />
          <div className="relative z-10 w-full max-w-lg max-h-[90dvh] overflow-y-auto bg-white dark:bg-[#16161C] rounded-2xl border border-slate-200 dark:border-white/10 shadow-2xl p-5 sm:p-6 space-y-5 animate-in fade-in zoom-in-95">
            <div className="flex items-start justify-between border-b border-slate-100 dark:border-white/10 pb-3">
              <div>
                <h3 className="font-serif text-lg font-bold text-slate-900 dark:text-white">
                  {t('pos.confirmTitle')}
                </h3>
                <p className="text-xs text-slate-500 dark:text-slate-400 mt-0.5">
                  {t('pos.confirmDesc')}
                </p>
              </div>
              <button
                type="button"
                disabled={saleMutation.isPending}
                onClick={() => setIsConfirmModalOpen(false)}
                className="p-1 text-slate-400 hover:text-slate-600 dark:hover:text-white rounded-lg"
              >
                <X className="w-5 h-5" />
              </button>
            </div>

            {/* Customer & Payment Details */}
            <div className="grid grid-cols-2 gap-3 bg-slate-50 dark:bg-white/5 p-3.5 rounded-xl text-xs">
              <div>
                <p className="text-[10px] uppercase font-bold text-slate-400">{t('pos.buyerName')}</p>
                <p className="font-semibold text-slate-900 dark:text-white mt-0.5">
                  {customerName.trim() || t('pos.walkIn')}
                </p>
              </div>
              <div>
                <p className="text-[10px] uppercase font-bold text-slate-400">{t('pos.phone')}</p>
                <p className="font-semibold text-slate-900 dark:text-white mt-0.5">
                  {customerPhone.trim() || '—'}
                </p>
              </div>
              <div>
                <p className="text-[10px] uppercase font-bold text-slate-400">{t('pos.paymentMethod')}</p>
                <p className="font-semibold text-emerald-600 dark:text-emerald-400 mt-0.5">
                  {resolvedPaymentMethod}
                </p>
              </div>
              <div>
                <p className="text-[10px] uppercase font-bold text-slate-400">{t('pos.promoCode')}</p>
                <p className="font-semibold text-slate-900 dark:text-white mt-0.5">
                  {appliedCoupon || t('pos.none')}
                </p>
              </div>
              {notes.trim() && (
                <div className="col-span-2 pt-1 border-t border-slate-200/70 dark:border-white/10">
                  <p className="text-[10px] uppercase font-bold text-slate-400">{t('pos.saleNote')}</p>
                  <p className="text-slate-700 dark:text-slate-300 mt-0.5">{notes.trim()}</p>
                </div>
              )}
            </div>

            {/* Items Summary */}
            <div className="space-y-2 max-h-48 overflow-y-auto pr-1">
              <p className="text-[10px] uppercase font-bold tracking-wider text-slate-400">
                {t('pos.colItems')} ({cart.reduce((sum, i) => sum + i.quantity, 0)})
              </p>
              {cart.map((item) => (
                <div
                  key={item.key}
                  className="flex items-center justify-between text-xs py-1.5 border-b border-slate-100 dark:border-white/5 last:border-0"
                >
                  <div className="min-w-0 pr-3">
                    <p className="font-semibold text-slate-900 dark:text-white truncate">
                      {item.name}
                      {item.variantName ? ` (${item.variantName})` : ''}
                    </p>
                    <p className="text-[11px] text-slate-500">
                      {formatPrice(item.unitPrice)} × {item.quantity}
                    </p>
                  </div>
                  <span className="font-bold text-slate-900 dark:text-white shrink-0">
                    {formatPrice(item.unitPrice * item.quantity)}
                  </span>
                </div>
              ))}
            </div>

            {/* Totals */}
            <div className="space-y-1.5 pt-3 border-t border-slate-100 dark:border-white/10 text-xs">
              <div className="flex justify-between text-slate-500">
                <span>{t('pos.subtotal')}</span>
                <span>{formatPrice(subTotal)}</span>
              </div>
              {discountAmount > 0 && (
                <div className="flex justify-between text-emerald-600 dark:text-emerald-400">
                  <span>{t('pos.discount')} ({appliedCoupon})</span>
                  <span>-{formatPrice(discountAmount)}</span>
                </div>
              )}
              <div className="flex justify-between text-base font-bold text-slate-900 dark:text-white pt-1">
                <span>{t('pos.totalToCharge')}</span>
                <span className="text-emerald-600 dark:text-emerald-400">
                  {formatPrice(totalAmount)}
                </span>
              </div>
            </div>

            <div className="flex justify-end gap-2.5 pt-2">
              <button
                type="button"
                disabled={saleMutation.isPending}
                onClick={() => setIsConfirmModalOpen(false)}
                className="px-4 py-2.5 rounded-xl border border-slate-200 dark:border-white/10 text-xs font-semibold text-slate-700 dark:text-slate-300 hover:bg-slate-100 dark:hover:bg-white/5 transition-colors"
              >
                {t('common.cancel')}
              </button>
              <button
                type="button"
                disabled={saleMutation.isPending}
                onClick={handleConfirmSale}
                className="px-5 py-2.5 rounded-xl bg-emerald-600 hover:bg-emerald-700 disabled:opacity-50 text-white text-xs font-bold uppercase tracking-wider transition-colors shadow-sm"
              >
                {saleMutation.isPending ? t('pos.recording') : t('pos.confirmComplete')}
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
};
