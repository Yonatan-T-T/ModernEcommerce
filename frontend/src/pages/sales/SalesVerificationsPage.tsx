import React, { useState } from 'react';
import { useQuery, useMutation, useQueryClient } from '@tanstack/react-query';
import { useDispatch } from 'react-redux';
import { fetchStockVerifications, reviewStockVerification } from '@/api/queries';
import { StockVerification } from '@/types';
import { formatPrice } from '@/utils/cn';
import { showToast } from '@/store/slices/toastSlice';
import {
  CheckCircle2,
  XCircle,
  Clock,
  MessageSquareWarning,
  PackagePlus,
  RefreshCw,
} from 'lucide-react';

export const SalesVerificationsPage: React.FC = () => {
  const dispatch = useDispatch();
  const queryClient = useQueryClient();

  const [statusFilter, setStatusFilter] = useState<number | undefined>(0); // Default: Pending
  const [denyTarget, setDenyTarget] = useState<StockVerification | null>(null);
  const [denyComment, setDenyComment] = useState('');
  const [acceptTarget, setAcceptTarget] = useState<StockVerification | null>(null);
  const [acceptComment, setAcceptComment] = useState('');

  const { data: verifications = [], isLoading } = useQuery({
    queryKey: ['stock-verifications', statusFilter],
    queryFn: () => fetchStockVerifications(statusFilter),
  });

  const reviewMutation = useMutation({
    mutationFn: ({ id, accepted, comment }: { id: number; accepted: boolean; comment?: string }) =>
      reviewStockVerification(id, { accepted, comment }),
    onSuccess: (updated) => {
      queryClient.invalidateQueries({ queryKey: ['stock-verifications'] });
      setDenyTarget(null);
      setDenyComment('');
      setAcceptTarget(null);
      setAcceptComment('');
      dispatch(
        showToast({
          message:
            updated.status === 1
              ? `Verified & accepted "${updated.productName}".`
              : `Denied "${updated.productName}" with comment.`,
          type: updated.status === 1 ? 'success' : 'info',
        })
      );
    },
    onError: (err: any) => {
      dispatch(
        showToast({
          message: err.response?.data?.message || 'Failed to submit verification.',
          type: 'error',
        })
      );
    },
  });

  const handleDenySubmit = (e: React.FormEvent) => {
    e.preventDefault();
    if (!denyTarget || !denyComment.trim()) return;
    reviewMutation.mutate({
      id: denyTarget.id,
      accepted: false,
      comment: denyComment.trim(),
    });
  };

  const handleAcceptSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    if (!acceptTarget) return;
    reviewMutation.mutate({
      id: acceptTarget.id,
      accepted: true,
      comment: acceptComment.trim() || undefined,
    });
  };

  return (
    <div className="space-y-6">
      <div className="flex flex-col sm:flex-row sm:items-end justify-between gap-4">
        <div>
          <span className="text-[10px] tracking-[0.2em] uppercase font-bold text-emerald-600 dark:text-emerald-400">
            Incoming Stock &amp; Catalog Audit
          </span>
          <h1 className="font-serif text-2xl font-bold text-slate-900 dark:text-white mt-0.5">
            Verify New Products &amp; Restocks
          </h1>
          <p className="text-xs text-slate-500 dark:text-slate-400 mt-0.5">
            Inspect quantities, SKUs, and prices added or restocked by Admin. Accept if accurate, or
            deny with a comment if anything is wrong.
          </p>
        </div>

        <div className="flex items-center gap-1.5 bg-white dark:bg-[#141418] p-1 rounded-xl border border-slate-200 dark:border-white/10">
          {[
            { label: 'Pending', value: 0 },
            { label: 'Accepted', value: 1 },
            { label: 'Denied', value: 2 },
            { label: 'All', value: undefined },
          ].map((tab) => (
            <button
              key={tab.label}
              onClick={() => setStatusFilter(tab.value)}
              className={`px-3 py-1.5 rounded-lg text-xs font-semibold transition-colors ${
                statusFilter === tab.value
                  ? 'bg-emerald-600 text-white'
                  : 'text-slate-600 dark:text-slate-400 hover:bg-slate-100 dark:hover:bg-white/5'
              }`}
            >
              {tab.label}
            </button>
          ))}
        </div>
      </div>

      {isLoading ? (
        <div className="space-y-3">
          {[1, 2, 3].map((n) => (
            <div
              key={n}
              className="h-28 rounded-2xl bg-white dark:bg-[#141418] border border-slate-200 dark:border-white/10 animate-pulse"
            />
          ))}
        </div>
      ) : verifications.length === 0 ? (
        <div className="p-12 text-center bg-white dark:bg-[#141418] rounded-2xl border border-slate-200/80 dark:border-white/10">
          <CheckCircle2 className="w-10 h-10 text-emerald-500 mx-auto mb-2 opacity-70" />
          <p className="text-sm font-semibold text-slate-700 dark:text-slate-300">
            No stock entries in this view.
          </p>
          <p className="text-xs text-slate-400 mt-1">
            When an Admin adds a new product or restocks inventory, it will appear here for your
            review.
          </p>
        </div>
      ) : (
        <div className="space-y-3">
          {verifications.map((item) => (
            <div
              key={item.id}
              className="bg-white dark:bg-[#141418] border border-slate-200/80 dark:border-white/10 rounded-2xl p-5 flex flex-col lg:flex-row lg:items-center justify-between gap-4 shadow-xs"
            >
              <div className="space-y-2 flex-1">
                <div className="flex flex-wrap items-center gap-2">
                  <span
                    className={`inline-flex items-center gap-1 px-2.5 py-0.5 rounded-full text-[10px] font-bold uppercase tracking-wider ${
                      item.verificationType === 'NewProduct'
                        ? 'bg-purple-500/10 text-purple-600 dark:text-purple-400'
                        : 'bg-blue-500/10 text-blue-600 dark:text-blue-400'
                    }`}
                  >
                    {item.verificationType === 'NewProduct' ? (
                      <PackagePlus className="w-3 h-3" />
                    ) : (
                      <RefreshCw className="w-3 h-3" />
                    )}
                    {item.verificationType === 'NewProduct' ? 'New Product' : 'Restock'}
                  </span>

                  <span className="text-[11px] font-mono text-slate-400">SKU: {item.sku}</span>

                  {item.status === 0 && (
                    <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-[10px] font-bold bg-amber-500/15 text-amber-600 dark:text-amber-400">
                      <Clock className="w-3 h-3" /> Pending Review
                    </span>
                  )}
                  {item.status === 1 && (
                    <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-[10px] font-bold bg-emerald-500/15 text-emerald-600 dark:text-emerald-400">
                      <CheckCircle2 className="w-3 h-3" /> Accepted
                    </span>
                  )}
                  {item.status === 2 && (
                    <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-[10px] font-bold bg-red-500/15 text-red-500">
                      <XCircle className="w-3 h-3" /> Denied
                    </span>
                  )}
                </div>

                <div>
                  <h3 className="text-base font-bold text-slate-900 dark:text-white">
                    {item.productName}
                    {item.variantName && (
                      <span className="text-sm font-normal text-slate-500 ml-2">
                        ({item.variantName})
                      </span>
                    )}
                  </h3>
                  <div className="flex flex-wrap gap-x-5 gap-y-1 mt-1.5 text-xs text-slate-600 dark:text-slate-300">
                    <span>
                      Selling Price:{' '}
                      <strong className="text-emerald-600 dark:text-emerald-400">
                        {formatPrice(item.sellingPrice)}
                      </strong>
                    </span>
                    <span>
                      Quantity Added: <strong>+{item.quantitySubmitted}</strong>
                    </span>
                    <span>
                      Stock: {item.previousStock} &rarr; <strong>{item.newStock}</strong>
                    </span>
                    <span className="text-slate-400">
                      By {item.submittedByName} • {new Date(item.submittedAt).toLocaleString()}
                    </span>
                  </div>
                  {item.adminNotes && (
                    <p className="text-xs text-slate-500 dark:text-slate-400 mt-1">
                      Admin Note: <em>{item.adminNotes}</em>
                    </p>
                  )}
                </div>

                {item.reviewComment && (
                  <div
                    className={`mt-2 p-2.5 rounded-xl text-xs flex items-start gap-2 ${
                      item.status === 2
                        ? 'bg-red-500/10 text-red-600 dark:text-red-400 border border-red-500/20'
                        : 'bg-emerald-500/10 text-emerald-700 dark:text-emerald-300'
                    }`}
                  >
                    <MessageSquareWarning className="w-4 h-4 shrink-0 mt-0.5" />
                    <div>
                      <span className="font-semibold">{item.reviewedByName}:</span>{' '}
                      {item.reviewComment}
                    </div>
                  </div>
                )}
              </div>

              {item.status === 0 && (
                <div className="flex items-center gap-2 shrink-0">
                  <button
                    type="button"
                    onClick={() => {
                      setAcceptTarget(item);
                      setAcceptComment('');
                    }}
                    className="px-4 py-2 rounded-xl bg-emerald-600 hover:bg-emerald-700 text-white text-xs font-semibold flex items-center gap-1.5 transition-colors"
                  >
                    <CheckCircle2 className="w-4 h-4" />
                    <span>Accept</span>
                  </button>
                  <button
                    type="button"
                    onClick={() => {
                      setDenyTarget(item);
                      setDenyComment('');
                    }}
                    className="px-4 py-2 rounded-xl bg-red-500/10 hover:bg-red-500 text-red-600 hover:text-white border border-red-500/20 text-xs font-semibold flex items-center gap-1.5 transition-colors"
                  >
                    <XCircle className="w-4 h-4" />
                    <span>Deny</span>
                  </button>
                </div>
              )}
            </div>
          ))}
        </div>
      )}

      {/* Accept Modal */}
      {acceptTarget && (
        <div className="fixed inset-0 z-50 flex items-center justify-center p-4">
          <div
            className="fixed inset-0 bg-black/60 backdrop-blur-sm"
            onClick={() => setAcceptTarget(null)}
          />
          <form
            onSubmit={handleAcceptSubmit}
            className="relative w-full max-w-md bg-white dark:bg-[#16161C] rounded-2xl border border-slate-200 dark:border-white/10 p-6 z-10 space-y-4 shadow-2xl"
          >
            <h3 className="font-serif text-lg font-bold text-slate-900 dark:text-white">
              Confirm Stock Acceptance
            </h3>
            <p className="text-xs text-slate-500 dark:text-slate-400">
              Confirm that <strong>{acceptTarget.productName}</strong> (+
              {acceptTarget.quantitySubmitted} units, price {formatPrice(acceptTarget.sellingPrice)}
              ) matches physical stock and pricing.
            </p>
            <textarea
              rows={2}
              value={acceptComment}
              onChange={(e) => setAcceptComment(e.target.value)}
              placeholder="Optional note (e.g. Counted and shelved)"
              className="w-full px-3.5 py-2.5 text-xs bg-slate-50 dark:bg-[#1C1C22] border border-slate-200 dark:border-white/10 rounded-xl"
            />
            <div className="flex justify-end gap-2">
              <button
                type="button"
                onClick={() => setAcceptTarget(null)}
                className="px-4 py-2 text-xs font-semibold rounded-xl border border-slate-200 dark:border-white/10"
              >
                Cancel
              </button>
              <button
                type="submit"
                disabled={reviewMutation.isPending}
                className="px-5 py-2 text-xs font-semibold rounded-xl bg-emerald-600 text-white hover:bg-emerald-700 disabled:opacity-50"
              >
                Confirm Accept
              </button>
            </div>
          </form>
        </div>
      )}

      {/* Deny Modal (Comment Required) */}
      {denyTarget && (
        <div className="fixed inset-0 z-50 flex items-center justify-center p-4">
          <div
            className="fixed inset-0 bg-black/60 backdrop-blur-sm"
            onClick={() => setDenyTarget(null)}
          />
          <form
            onSubmit={handleDenySubmit}
            className="relative w-full max-w-md bg-white dark:bg-[#16161C] rounded-2xl border border-slate-200 dark:border-white/10 p-6 z-10 space-y-4 shadow-2xl"
          >
            <h3 className="font-serif text-lg font-bold text-red-600 dark:text-red-400">
              Deny Stock / Product Entry
            </h3>
            <p className="text-xs text-slate-500 dark:text-slate-400">
              Explain what is wrong with <strong>{denyTarget.productName}</strong> (e.g. wrong
              quantity counted, wrong price, wrong SKU). Admin will see your comment.
            </p>
            <textarea
              rows={3}
              required
              value={denyComment}
              onChange={(e) => setDenyComment(e.target.value)}
              placeholder="e.g. Only 8 bottles arrived instead of 12, and price tag says 1,450."
              className="w-full px-3.5 py-2.5 text-xs bg-slate-50 dark:bg-[#1C1C22] border border-slate-200 dark:border-white/10 rounded-xl"
            />
            <div className="flex justify-end gap-2">
              <button
                type="button"
                onClick={() => setDenyTarget(null)}
                className="px-4 py-2 text-xs font-semibold rounded-xl border border-slate-200 dark:border-white/10"
              >
                Cancel
              </button>
              <button
                type="submit"
                disabled={!denyComment.trim() || reviewMutation.isPending}
                className="px-5 py-2 text-xs font-semibold rounded-xl bg-red-600 text-white hover:bg-red-700 disabled:opacity-50"
              >
                Submit Denial
              </button>
            </div>
          </form>
        </div>
      )}
    </div>
  );
};
