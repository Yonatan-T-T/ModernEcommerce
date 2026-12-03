import React from 'react';
import { useQuery } from '@tanstack/react-query';
import { fetchInStoreSales } from '@/api/queries';
import { formatPrice } from '@/utils/cn';
import { Receipt, UserCheck } from 'lucide-react';

export const SalesHistoryPage: React.FC = () => {
  const { data, isLoading } = useQuery({
    queryKey: ['in-store-sales'],
    queryFn: () => fetchInStoreSales(1, 50),
  });

  const orders = data?.items || [];

  return (
    <div className="space-y-6">
      <div>
        <span className="text-[10px] tracking-[0.2em] uppercase font-bold text-emerald-600 dark:text-emerald-400">
          In-Person Transactions
        </span>
        <h1 className="font-serif text-2xl font-bold text-slate-900 dark:text-white mt-0.5">
          In-Store Sales History
        </h1>
        <p className="text-xs text-slate-500 dark:text-slate-400 mt-0.5">
          All purchases recorded at the store counter.
        </p>
      </div>

      {isLoading ? (
        <div className="p-12 text-center text-xs text-slate-500">Loading in-store sales...</div>
      ) : orders.length === 0 ? (
        <div className="p-12 text-center bg-white dark:bg-[#141418] rounded-2xl border border-slate-200/80 dark:border-white/10 text-xs text-slate-500">
          No in-store sales have been recorded yet.
        </div>
      ) : (
        <div className="space-y-3">
          {orders.map((order) => (
            <div
              key={order.id}
              className="bg-white dark:bg-[#141418] rounded-2xl border border-slate-200/80 dark:border-white/10 p-5 space-y-3"
            >
              <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-2">
                <div className="flex items-center gap-2.5">
                  <Receipt className="w-4 h-4 text-emerald-600" />
                  <span className="font-mono text-sm font-bold text-slate-900 dark:text-white">
                    {order.orderNumber}
                  </span>
                  <span className="px-2 py-0.5 text-[10px] font-bold rounded-full bg-emerald-500/10 text-emerald-600">
                    {order.paymentMethod}
                  </span>
                </div>
                <div className="text-xs text-slate-500 flex items-center gap-3">
                  {order.recordedByName && (
                    <span className="inline-flex items-center gap-1">
                      <UserCheck className="w-3.5 h-3.5 text-emerald-600" />
                      Recorded by {order.recordedByName}
                    </span>
                  )}
                  <span>{new Date(order.createdAt).toLocaleString()}</span>
                </div>
              </div>

              <div className="text-xs text-slate-600 dark:text-slate-300">
                Buyer: <strong>{order.customerName}</strong>
                {order.customerPhone && order.customerPhone !== 'In-Store' && ` • ${order.customerPhone}`}
              </div>

              <div className="border-t border-slate-100 dark:border-white/10 pt-2.5 space-y-1">
                {order.items.map((item) => (
                  <div key={item.id} className="flex justify-between text-xs">
                    <span>
                      {item.quantity}x {item.productName}
                      {item.variantName ? ` (${item.variantName})` : ''}
                    </span>
                    <span className="font-semibold">{formatPrice(item.subTotal)}</span>
                  </div>
                ))}
              </div>

              <div className="border-t border-slate-100 dark:border-white/10 pt-2.5 flex justify-between items-center text-sm font-bold text-slate-900 dark:text-white">
                <span>Total Paid</span>
                <span>{formatPrice(order.totalAmount)}</span>
              </div>
            </div>
          ))}
        </div>
      )}
    </div>
  );
};
