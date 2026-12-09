import React, { useState } from 'react';
import { useQuery, useMutation, useQueryClient } from '@tanstack/react-query';
import { fetchAdminOrders, updateOrderStatus } from '@/api/queries';
import { Order } from '@/types';
import { formatPrice } from '@/utils/cn';
import { useTranslation, TranslationKey, ORDER_STATUS_KEYS } from '@/i18n/translations';
import {
  ShoppingBag,
  Truck,
  ExternalLink,
  X,
  CheckCircle2,
  Clock,
  Ban,
  FileText,
  DollarSign,
  TrendingUp,
} from 'lucide-react';

const STATUS_OPTIONS: { value: number; labelKey: TranslationKey }[] = [
  { value: 0, labelKey: 'ord.optPending' },
  { value: 1, labelKey: 'ord.optProcessing' },
  { value: 2, labelKey: 'ord.optShipped' },
  { value: 3, labelKey: 'ord.optDelivered' },
  { value: 4, labelKey: 'ord.optCancelled' },
];

const PAYMENT_STATUS_KEYS: Record<number, TranslationKey> = {
  0: 'ord.payPending',
  1: 'ord.payPaid',
  2: 'ord.payFailed',
  3: 'ord.payRefunded',
};

// Mirrors OrderStatusTransitions on the API (the server is the source of truth).
const ALLOWED_TRANSITIONS: Record<number, number[]> = {
  0: [1, 4], // Pending -> Processing, Cancelled
  1: [2, 3, 4], // Processing -> Shipped, Delivered, Cancelled
  2: [3], // Shipped -> Delivered
  3: [], // Delivered is final
  4: [], // Cancelled is final
};

const canTransition = (from: number, to: number) =>
  from === to || (ALLOWED_TRANSITIONS[from] ?? []).includes(to);

export const AdminOrdersPage: React.FC = () => {
  const { t } = useTranslation();
  const queryClient = useQueryClient();

  const [selectedStatus, setSelectedStatus] = useState<number | undefined>(undefined);
  const [selectedOrder, setSelectedOrder] = useState<Order | null>(null);
  const [isDetailsOpen, setIsDetailsOpen] = useState(false);

  // Status update state
  const [newStatus, setNewStatus] = useState<number>(0);
  const [newTracking, setNewTracking] = useState('');
  const [newPaymentStatus, setNewPaymentStatus] = useState<number>(0);
  const [statusNotes, setStatusNotes] = useState('');

  const { data: ordersData, isLoading } = useQuery({
    queryKey: ['admin-orders', selectedStatus],
    queryFn: () => fetchAdminOrders(1, 50, selectedStatus),
  });

  const orders = ordersData?.items || [];

  const [statusError, setStatusError] = useState<string | null>(null);

  const updateMutation = useMutation({
    mutationFn: ({ id, data }: { id: number; data: any }) => updateOrderStatus(id, data),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['admin-orders'] });
      queryClient.invalidateQueries({ queryKey: ['admin-analytics'] });
      queryClient.invalidateQueries({ queryKey: ['admin-inventory-overview'] });
      setIsDetailsOpen(false);
    },
    onError: (err: any) => {
      setStatusError(
        err?.response?.data?.message ||
          err?.response?.data?.errors?.[0] ||
          err?.message ||
          t('ord.updateError')
      );
    },
  });

  const openOrderDetails = (order: Order) => {
    setStatusError(null);
    setSelectedOrder(order);
    setNewStatus(order.status);
    setNewTracking(order.trackingNumber || '');
    setNewPaymentStatus(order.paymentStatus);
    setStatusNotes(order.notes || '');
    setIsDetailsOpen(true);
  };

  const handleUpdateStatus = (e: React.FormEvent) => {
    e.preventDefault();
    if (!selectedOrder) return;

    updateMutation.mutate({
      id: selectedOrder.id,
      data: {
        status: newStatus,
        trackingNumber: newTracking || undefined,
        paymentStatus: newPaymentStatus,
        notes: statusNotes || undefined,
      },
    });
  };

  const statusColors: Record<number, string> = {
    0: 'bg-amber-100 text-amber-800 dark:bg-amber-950/40 dark:text-amber-300',
    1: 'bg-blue-100 text-blue-800 dark:bg-blue-950/40 dark:text-blue-300',
    2: 'bg-indigo-100 text-indigo-800 dark:bg-indigo-950/40 dark:text-indigo-300',
    3: 'bg-emerald-100 text-emerald-800 dark:bg-emerald-950/40 dark:text-emerald-300',
    4: 'bg-red-100 text-red-800 dark:bg-red-950/40 dark:text-red-300',
  };

  return (
    <div className="space-y-6">
      {/* Header */}
      <div className="flex flex-col sm:flex-row justify-between sm:items-center gap-4">
        <div>
          <span className="text-[10px] tracking-[0.2em] uppercase font-bold text-roseGold">
            {t('ord.eyebrow')}
          </span>
          <h1 className="font-serif text-2xl font-bold text-slate-900 dark:text-white mt-0.5">
            {t('ord.title')}
          </h1>
          <p className="text-xs text-slate-500 dark:text-slate-400 mt-0.5">
            {t('ord.subtitle')}
          </p>
        </div>

        {/* Status Filter */}
        <div className="flex items-center space-x-2">
          <select
            value={selectedStatus === undefined ? '' : selectedStatus}
            onChange={(e) => setSelectedStatus(e.target.value === '' ? undefined : Number(e.target.value))}
            className="px-3.5 py-2 text-xs bg-white dark:bg-[#16161C] border border-slate-200 dark:border-white/10 rounded-xl text-slate-900 dark:text-white focus:outline-none focus:border-roseGold font-medium"
          >
            <option value="">{t('ord.allOrders')} ({orders.length})</option>
            <option value={0}>{t('status.pending')}</option>
            <option value={1}>{t('status.processing')}</option>
            <option value={2}>{t('status.shipped')}</option>
            <option value={3}>{t('status.delivered')}</option>
            <option value={4}>{t('status.cancelled')}</option>
          </select>
        </div>
      </div>

      {/* Orders Table */}
      <div className="bg-white dark:bg-[#141418] rounded-2xl border border-slate-200 dark:border-white/10 shadow-xs overflow-hidden">
        <div className="overflow-x-auto">
          <table className="w-full text-left text-xs">
            <thead className="bg-slate-50/80 dark:bg-white/[0.03] text-slate-500 dark:text-slate-400 uppercase tracking-wider text-[10px] border-b border-slate-100 dark:border-white/10">
              <tr>
                <th className="py-3 px-4">{t('ord.colRef')}</th>
                <th className="py-3 px-4">{t('ord.colCustomer')}</th>
                <th className="py-3 px-4">{t('ord.colDate')}</th>
                <th className="py-3 px-4">{t('prod.colStatus')}</th>
                <th className="py-3 px-4">{t('dash.revenue')}</th>
                <th className="py-3 px-4">{t('ord.colCost')}</th>
                <th className="py-3 px-4">{t('dash.netProfit')}</th>
                <th className="py-3 px-4 text-right">{t('ord.colAction')}</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-slate-100 dark:divide-white/5">
              {isLoading ? (
                <tr>
                  <td colSpan={8} className="py-8 text-center text-slate-400">{t('ord.loading')}</td>
                </tr>
              ) : orders.length === 0 ? (
                <tr>
                  <td colSpan={8} className="py-8 text-center text-slate-400">{t('ord.none')}</td>
                </tr>
              ) : (
                orders.map((o) => (
                  <tr key={o.id} className="hover:bg-slate-50/70 dark:hover:bg-white/[0.02] transition-colors">
                    <td className="py-3.5 px-4 font-mono font-bold text-slate-900 dark:text-white">
                      {o.orderNumber}
                    </td>
                    <td className="py-3.5 px-4">
                      <p className="font-semibold text-slate-900 dark:text-white">{o.customerName}</p>
                      <p className="text-[10px] text-slate-400">{o.customerEmail}</p>
                    </td>
                    <td className="py-3.5 px-4 text-slate-500 dark:text-slate-400">
                      {new Date(o.createdAt).toLocaleDateString()}
                    </td>
                    <td className="py-3.5 px-4">
                      <span className={`px-2 py-0.5 rounded-full text-[10px] font-bold uppercase ${statusColors[o.status] || ''}`}>
                        {t(ORDER_STATUS_KEYS[o.status] ?? 'status.pending')}
                      </span>
                      <p className={`mt-1 text-[10px] font-semibold ${o.paymentStatus === 1 ? 'text-emerald-600 dark:text-emerald-400' : 'text-amber-600 dark:text-amber-400'}`}>
                        {t('ord.payment')}: {t(PAYMENT_STATUS_KEYS[o.paymentStatus] ?? 'ord.payPending')}
                      </p>
                    </td>
                    <td className="py-3.5 px-4 font-bold text-slate-900 dark:text-white">{formatPrice(o.totalAmount)}</td>
                    <td className="py-3.5 px-4 text-slate-500 dark:text-slate-400">{formatPrice(o.totalCost)}</td>
                    <td className="py-3.5 px-4 font-bold text-emerald-600 dark:text-emerald-400">
                      {formatPrice(o.netProfit)}
                    </td>
                    <td className="py-3.5 px-4 text-right">
                      <button
                        onClick={() => openOrderDetails(o)}
                        className="px-3 py-1 bg-slate-100 dark:bg-white/10 text-slate-700 dark:text-slate-200 hover:bg-roseGold hover:text-white dark:hover:bg-roseGold dark:hover:text-white rounded-lg text-xs font-semibold transition-colors"
                      >
                        {t('ord.open')}
                      </button>
                    </td>
                  </tr>
                ))
              )}
            </tbody>
          </table>
        </div>
      </div>

      {/* Order Details & Status Updater Modal */}
      {isDetailsOpen && selectedOrder && (
        <div className="fixed inset-0 z-50 flex items-center justify-center p-4">
          <div className="fixed inset-0 bg-black/60 backdrop-blur-sm" onClick={() => setIsDetailsOpen(false)} />

          <div className="relative w-full max-w-2xl bg-white dark:bg-[#16161C] rounded-2xl shadow-2xl border border-slate-200 dark:border-white/10 p-6 sm:p-8 max-h-[90dvh] overflow-y-auto z-10 space-y-6">
            <div className="flex justify-between items-start border-b border-slate-100 dark:border-white/10 pb-4">
              <div>
                <span className="text-[10px] tracking-widest uppercase font-bold text-roseGold">{t('ord.details')}</span>
                <h3 className="font-serif text-xl font-bold text-slate-900 dark:text-white">
                  {t('ord.order')} #{selectedOrder.orderNumber}
                </h3>
                <p className="text-xs text-slate-400">{t('ord.placedOn')} {new Date(selectedOrder.createdAt).toLocaleString()}</p>
              </div>
              <button
                onClick={() => setIsDetailsOpen(false)}
                aria-label={t('ord.close')}
                className="text-slate-400 hover:text-slate-600 dark:hover:text-white p-1 rounded-lg"
              >
                <X className="w-5 h-5" />
              </button>
            </div>

            {/* Profit & Financial Breakdown Box */}
            <div className="p-4 rounded-xl bg-slate-50 dark:bg-[#1C1C22] border border-slate-200 dark:border-white/10 grid grid-cols-1 sm:grid-cols-3 gap-3 sm:gap-4 text-xs">
              <div>
                <span className="text-[10px] text-slate-500 uppercase font-semibold">{t('ord.revenue')}</span>
                <p className="font-serif text-base font-bold text-slate-900 dark:text-white mt-0.5">
                  {formatPrice(selectedOrder.totalAmount)}
                </p>
              </div>
              <div>
                <span className="text-[10px] text-slate-500 uppercase font-semibold">{t('ord.cost')}</span>
                <p className="font-serif text-base font-bold text-slate-500 mt-0.5">
                  {formatPrice(selectedOrder.totalCost)}
                </p>
              </div>
              <div>
                <span className="text-[10px] text-emerald-600 dark:text-emerald-400 uppercase font-semibold">{t('ord.profit')}</span>
                <p className="font-serif text-base font-bold text-emerald-600 dark:text-emerald-400 mt-0.5">
                  {formatPrice(selectedOrder.netProfit)} ({selectedOrder.profitMargin}%)
                </p>
              </div>
            </div>

            {/* Items with Profit per item */}
            <div className="space-y-3">
              <h4 className="font-semibold text-xs uppercase tracking-wider text-slate-700 dark:text-slate-300">
                {t('ord.items')}
              </h4>
              <div className="divide-y divide-slate-100 dark:divide-white/5 border border-slate-200 dark:border-white/10 rounded-xl overflow-hidden">
                {selectedOrder.items.map((i) => (
                  <div key={i.id} className="p-3.5 flex items-center justify-between text-xs bg-white dark:bg-[#16161C]">
                    <div className="flex items-center space-x-3">
                      <img
                        src={i.productImageUrl || 'https://images.unsplash.com/photo-1522337360788-8b13dee7a37e?w=80'}
                        alt=""
                        className="w-10 h-10 object-cover rounded-lg border border-slate-200 dark:border-white/10 shrink-0"
                      />
                      <div>
                        <p className="font-semibold text-slate-900 dark:text-white">{i.productName}</p>
                        {i.variantName && <p className="text-[10px] text-roseGold">{i.variantName}</p>}
                        <p className="text-[10px] text-slate-400">{t('ord.unitPrice')}: {formatPrice(i.unitPrice)} | {t('ord.unitCost')}: {formatPrice(i.unitCost)}</p>
                      </div>
                    </div>
                    <div className="text-right">
                      <p className="font-bold text-slate-900 dark:text-white">{formatPrice(i.subTotal)} ({i.quantity}x)</p>
                      <p className="text-[10px] font-semibold text-emerald-600 dark:text-emerald-400">{t('ord.itemProfit')}: +{formatPrice(i.profit)}</p>
                    </div>
                  </div>
                ))}
              </div>
            </div>

            {/* Status & Courier Fulfillment Form */}
            <form onSubmit={handleUpdateStatus} className="pt-4 border-t border-slate-100 dark:border-white/10 space-y-4 text-xs">
              <h4 className="font-semibold uppercase tracking-wider text-slate-700 dark:text-slate-300">
                {t('ord.controls')}
              </h4>

              <div className="grid grid-cols-2 gap-4">
                <div>
                  <label className="block text-xs font-semibold text-slate-700 dark:text-slate-300 mb-1">
                    {t('ord.status')}
                  </label>
                  <select
                    value={newStatus}
                    onChange={(e) => setNewStatus(Number(e.target.value))}
                    className="w-full px-3.5 py-2.5 bg-slate-50 dark:bg-[#1C1C22] border border-slate-200 dark:border-white/10 text-slate-900 dark:text-white rounded-xl font-semibold"
                  >
                    {STATUS_OPTIONS.map((opt) => (
                      <option
                        key={opt.value}
                        value={opt.value}
                        disabled={!canTransition(selectedOrder.status, opt.value)}
                      >
                        {t(opt.labelKey)}
                      </option>
                    ))}
                  </select>
                </div>

                <div>
                  <label className="block text-xs font-semibold text-slate-700 dark:text-slate-300 mb-1">
                    {t('ord.tracking')}
                  </label>
                  <input
                    type="text"
                    value={newTracking}
                    onChange={(e) => setNewTracking(e.target.value)}
                    placeholder="e.g. 1Z9999999999999999"
                    className="w-full px-3.5 py-2.5 bg-slate-50 dark:bg-[#1C1C22] border border-slate-200 dark:border-white/10 text-slate-900 dark:text-white rounded-xl font-mono"
                  />
                </div>

                <div>
                  <label className="block text-xs font-semibold text-slate-700 dark:text-slate-300 mb-1">
                    {t('ord.paymentStatus')} ({selectedOrder.paymentMethod})
                  </label>
                  <select
                    value={newPaymentStatus}
                    onChange={(e) => setNewPaymentStatus(Number(e.target.value))}
                    className="w-full px-3.5 py-2.5 bg-slate-50 dark:bg-[#1C1C22] border border-slate-200 dark:border-white/10 text-slate-900 dark:text-white rounded-xl font-semibold"
                  >
                    <option value={0}>{t('ord.payPending')}</option>
                    <option value={1}>{t('ord.payPaid')}</option>
                    <option value={2}>{t('ord.payFailed')}</option>
                    <option value={3}>{t('ord.payRefunded')}</option>
                  </select>
                </div>
              </div>

              {statusError && (
                <div
                  role="alert"
                  className="p-3 rounded-xl bg-red-50 dark:bg-red-500/10 border border-red-200 dark:border-red-500/30 text-red-700 dark:text-red-300 text-xs"
                >
                  {statusError}
                </div>
              )}

              <div className="flex justify-end space-x-3 pt-2">
                <button
                  type="button"
                  onClick={() => setIsDetailsOpen(false)}
                  className="px-4 py-2 border border-slate-200 dark:border-white/10 text-slate-700 dark:text-slate-300 rounded-xl hover:bg-slate-100 dark:hover:bg-white/5 transition-colors"
                >
                  {t('ord.close')}
                </button>
                <button
                  type="submit"
                  disabled={updateMutation.isPending}
                  className="px-6 py-2 bg-roseGold text-white rounded-xl font-semibold uppercase tracking-wider hover:bg-roseGold-dark disabled:opacity-50 transition-colors shadow-xs"
                >
                  {updateMutation.isPending ? t('ord.updating') : t('ord.save')}
                </button>
              </div>
            </form>
          </div>
        </div>
      )}
    </div>
  );
};
