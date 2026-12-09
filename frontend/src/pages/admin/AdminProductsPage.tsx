import React, { useEffect, useState } from 'react';
import { useQuery, useMutation, useQueryClient } from '@tanstack/react-query';
import {
  fetchProducts,
  fetchCategories,
  fetchBrands,
  createProduct,
  updateProduct,
  deleteProduct,
  toggleProductActive,
  generateProductDescription,
  fetchNextSku,
} from '@/api/queries';
import { Product } from '@/types';
import { formatPrice } from '@/utils/cn';
import { useTranslation } from '@/i18n/translations';
import { NumberInput } from '@/components/common/NumberInput';
import {
  Plus,
  Search,
  Edit2,
  Trash2,
  X,
  Package,
  Check,
  AlertCircle,
  Eye,
  Filter,
  ShoppingBag,
  Star,
  Heart,
  ArrowLeft,
  Sparkles,
  Loader2,
  RefreshCw,
  Lock,
} from 'lucide-react';

export const AdminProductsPage: React.FC = () => {
  const { t } = useTranslation();
  const queryClient = useQueryClient();

  const [search, setSearch] = useState('');
  const [selectedCategory, setSelectedCategory] = useState<number | undefined>(undefined);
  const [isModalOpen, setIsModalOpen] = useState(false);
  const [isPreviewMode, setIsPreviewMode] = useState(false);
  const [editingProduct, setEditingProduct] = useState<Product | null>(null);

  // Form State
  const initialForm = {
    name: '',
    shortDescription: '',
    description: '',
    sku: '',
    price: 0,
    costPrice: 0,
    compareAtPrice: 0,
    categoryId: 1,
    brandId: 1,
    skinType: 0,
    ingredients: '',
    howToUse: '',
    stockQuantity: 50,
    lowStockThreshold: 10,
    isActive: true,
    isFeatured: false,
    isBestSeller: false,
    imageUrls: ['https://images.unsplash.com/photo-1522337360788-8b13dee7a37e?w=800'],
    variants: [
      {
        id: undefined as number | undefined,
        sku: '',
        variantName: 'Default Size (50ml)',
        size: '50ml',
        shade: '',
        shadeColorHex: '',
        price: 0,
        costPrice: 0,
        stockQuantity: 50,
        isActive: true,
      },
    ],
  };

  const [formData, setFormData] = useState(initialForm);
  const [formError, setFormError] = useState<string | null>(null);
  const [aiWritten, setAiWritten] = useState(false);
  // While false, the SKU field follows the system's suggestion for the selected category.
  const [skuTouched, setSkuTouched] = useState(false);

  const getApiErrorMessage = (err: any) =>
    err?.response?.data?.message ||
    err?.response?.data?.errors?.[0] ||
    err?.message ||
    t('prod.saveError');

  // Queries
  const { data: categories = [] } = useQuery({
    queryKey: ['admin-categories'],
    queryFn: () => fetchCategories(true),
  });

  const { data: brands = [] } = useQuery({
    queryKey: ['admin-brands'],
    queryFn: () => fetchBrands(true),
  });

  const { data: productsData, isLoading } = useQuery({
    queryKey: ['admin-products', { search, categoryId: selectedCategory }],
    queryFn: () => fetchProducts({ search, categoryId: selectedCategory, pageSize: 50 }),
  });

  const products = productsData?.items || [];

  const isCreating = isModalOpen && !editingProduct;
  const { data: suggestedSku, isFetching: isFetchingSku } = useQuery({
    queryKey: ['next-sku', formData.categoryId],
    queryFn: () => fetchNextSku(formData.categoryId),
    enabled: isCreating && formData.categoryId > 0,
    staleTime: 0,
  });

  useEffect(() => {
    if (isCreating && !skuTouched && suggestedSku) {
      setFormData((prev) => ({ ...prev, sku: suggestedSku }));
    }
  }, [isCreating, skuTouched, suggestedSku]);

  // Mutations
  const createMutation = useMutation({
    mutationFn: createProduct,
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['admin-products'] });
      queryClient.invalidateQueries({ queryKey: ['next-sku'] });
      setIsModalOpen(false);
      resetForm();
    },
    onError: (err: any) => {
      setFormError(getApiErrorMessage(err));
    },
  });

  const updateMutation = useMutation({
    mutationFn: ({ id, data }: { id: number; data: any }) => updateProduct(id, data),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['admin-products'] });
      setIsModalOpen(false);
      resetForm();
    },
    onError: (err: any) => {
      setFormError(getApiErrorMessage(err));
    },
  });

  const deleteMutation = useMutation({
    mutationFn: deleteProduct,
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['admin-products'] });
    },
    onError: (err: any) => {
      // e.g. products with sales or stock history can't be deleted, only deactivated
      alert(
        err?.response?.data?.message ||
          err?.response?.data?.errors?.[0] ||
          t('prod.deleteError')
      );
    },
  });

  const toggleActiveMutation = useMutation({
    mutationFn: toggleProductActive,
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['admin-products'] });
    },
  });

  const describeMutation = useMutation({
    mutationFn: generateProductDescription,
    onSuccess: (result) => {
      // Functional update: the admin may have kept typing while the AI was writing.
      setFormData((prev) => ({
        ...prev,
        shortDescription: result.shortDescription || prev.shortDescription,
        description: result.description,
      }));
      setAiWritten(true);
    },
    onError: (err: any) => {
      setFormError(
        err?.response?.data?.message || err?.response?.data?.errors?.[0] || t('prod.aiError')
      );
    },
  });

  const handleGenerateDescription = () => {
    const name = formData.name.trim();
    if (!name) {
      setFormError(t('prod.aiNeedName'));
      return;
    }
    if (
      (formData.description.trim() || formData.shortDescription.trim()) &&
      !confirm(t('prod.aiConfirmReplace'))
    ) {
      return;
    }
    setFormError(null);
    describeMutation.mutate({
      name,
      categoryName: categories.find((c) => c.id === formData.categoryId)?.name,
      brandName: brands.find((b) => b.id === formData.brandId)?.name,
    });
  };

  const resetForm = () => {
    setFormData(initialForm);
    setEditingProduct(null);
    setIsPreviewMode(false);
    setFormError(null);
    setAiWritten(false);
    setSkuTouched(false);
  };

  const openCreateModal = () => {
    resetForm();
    setIsModalOpen(true);
  };

  const openEditModal = (p: Product) => {
    setFormError(null);
    setAiWritten(false);
    setEditingProduct(p);
    setFormData({
      name: p.name,
      shortDescription: p.shortDescription || '',
      description: p.description || '',
      sku: p.sku,
      price: p.price,
      costPrice: p.costPrice,
      compareAtPrice: p.compareAtPrice || 0,
      categoryId: p.categoryId,
      brandId: p.brandId,
      skinType: p.skinType,
      ingredients: p.ingredients || '',
      howToUse: p.howToUse || '',
      stockQuantity: p.stockQuantity,
      lowStockThreshold: p.lowStockThreshold,
      isActive: p.isActive,
      isFeatured: p.isFeatured,
      isBestSeller: p.isBestSeller,
      imageUrls: p.images?.map((i) => i.imageUrl) || ['https://images.unsplash.com/photo-1522337360788-8b13dee7a37e?w=800'],
      variants: p.variants?.map((v) => ({
        id: v.id as number | undefined,
        sku: v.sku,
        variantName: v.variantName,
        size: v.size || '',
        shade: v.shade || '',
        shadeColorHex: v.shadeColorHex || '',
        price: v.price,
        costPrice: v.costPrice,
        stockQuantity: v.stockQuantity,
        isActive: v.isActive,
      })) || [],
    });
    setIsModalOpen(true);
  };

  const handleFormSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    setFormError(null);
    if (editingProduct) {
      updateMutation.mutate({ id: editingProduct.id, data: { ...formData, id: editingProduct.id } });
    } else {
      // An untouched suggestion is sent blank so the server assigns the number at save time
      // (another admin may have taken the suggested one in the meantime).
      createMutation.mutate(skuTouched ? formData : { ...formData, sku: '' });
    }
  };

  return (
    <div className="space-y-6">
      {/* Header */}
      <div className="flex flex-col sm:flex-row justify-between sm:items-center gap-4">
        <div>
          <span className="text-[10px] tracking-[0.2em] uppercase font-bold text-roseGold">
            {t('prod.eyebrow')}
          </span>
          <h1 className="font-serif text-2xl font-bold text-slate-900 dark:text-white mt-0.5">
            {t('prod.title')}
          </h1>
          <p className="text-xs text-slate-500 dark:text-slate-400 mt-0.5">
            {t('prod.subtitle')}
          </p>
        </div>

        <button
          onClick={openCreateModal}
          className="px-5 py-2.5 bg-roseGold text-white rounded-full text-xs font-semibold uppercase tracking-wider hover:bg-roseGold-dark transition-all flex items-center gap-2 shadow-sm self-start sm:self-auto"
        >
          <Plus className="w-4 h-4" />
          <span>{t('admin.addNewFormulation')}</span>
        </button>
      </div>

      {/* Filter / Search Bar */}
      <div className="flex flex-wrap items-center gap-3">
        <div className="relative flex-1 max-w-sm">
          <Search className="w-4 h-4 text-slate-400 absolute left-3 top-2.5" />
          <input
            type="text"
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            placeholder={t('prod.searchPlaceholder')}
            className="w-full pl-9 pr-3 py-2 text-xs bg-white dark:bg-[#16161C] border border-slate-200 dark:border-white/10 text-slate-900 dark:text-white placeholder:text-slate-400 rounded-xl focus:outline-none focus:border-roseGold"
          />
        </div>

        <select
          value={selectedCategory || ''}
          onChange={(e) => setSelectedCategory(e.target.value ? Number(e.target.value) : undefined)}
          className="px-3 py-2 text-xs bg-white dark:bg-[#16161C] border border-slate-200 dark:border-white/10 rounded-xl text-slate-700 dark:text-slate-200 focus:outline-none focus:border-roseGold font-medium"
        >
          <option value="">{t('prod.allCategories')}</option>
          {categories.map((c) => (
            <option key={c.id} value={c.id}>{c.name}</option>
          ))}
        </select>
      </div>

      {/* Products Table */}
      <div className="bg-white dark:bg-[#141418] rounded-2xl border border-slate-200 dark:border-white/10 shadow-xs overflow-hidden">
        <div className="overflow-x-auto">
          <table className="w-full text-left text-xs">
            <thead className="bg-slate-50/80 dark:bg-white/[0.03] text-slate-500 dark:text-slate-400 uppercase tracking-wider text-[10px] border-b border-slate-100 dark:border-white/10">
              <tr>
                <th className="py-3 px-4">{t('dash.colProduct')}</th>
                <th className="py-3 px-4">{t('prod.colCategory')}</th>
                <th className="py-3 px-4">{t('dash.colSellingPrice')}</th>
                <th className="py-3 px-4">{t('prod.colCostPrice')}</th>
                <th className="py-3 px-4">{t('dash.colMargin')}</th>
                <th className="py-3 px-4">{t('prod.colStock')}</th>
                <th className="py-3 px-4">{t('prod.colStatus')}</th>
                <th className="py-3 px-4 text-right">{t('prod.colActions')}</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-slate-100 dark:divide-white/5">
              {isLoading ? (
                <tr>
                  <td colSpan={8} className="py-12 text-center text-slate-400">{t('prod.loading')}</td>
                </tr>
              ) : products.length === 0 ? (
                <tr>
                  <td colSpan={8} className="py-12 text-center text-slate-400">{t('prod.none')}</td>
                </tr>
              ) : (
                products.map((p) => {
                  const margin = p.price > 0 ? Math.round(((p.price - p.costPrice) / p.price) * 100) : 0;
                  return (
                    <tr key={p.id} className="hover:bg-slate-50/70 dark:hover:bg-white/[0.02] transition-colors">
                      <td className="py-3.5 px-4 flex items-center space-x-3">
                        <img
                          src={p.primaryImageUrl || 'https://images.unsplash.com/photo-1522337360788-8b13dee7a37e?w=80'}
                          alt=""
                          className="w-10 h-10 object-cover rounded-lg border border-slate-200 dark:border-white/10 shrink-0"
                        />
                        <div>
                          <p className="font-semibold text-slate-900 dark:text-white">{p.name}</p>
                          <p className="text-[10px] font-mono text-slate-400">SKU: {p.sku}</p>
                        </div>
                      </td>
                      <td className="py-3.5 px-4 text-slate-600 dark:text-slate-300">{p.categoryName}</td>
                      <td className="py-3.5 px-4 font-bold text-slate-900 dark:text-white">{formatPrice(p.price)}</td>
                      <td className="py-3.5 px-4 text-slate-500 dark:text-slate-400">{formatPrice(p.costPrice)}</td>
                      <td className="py-3.5 px-4 font-bold text-emerald-600 dark:text-emerald-400">{margin}%</td>
                      <td className="py-3.5 px-4">
                        <span
                          className={`font-bold ${
                            p.stockQuantity <= p.lowStockThreshold ? 'text-amber-500' : 'text-slate-900 dark:text-white'
                          }`}
                        >
                          {p.stockQuantity}
                        </span>
                      </td>
                      <td className="py-3.5 px-4">
                        <button
                          onClick={() => toggleActiveMutation.mutate(p.id)}
                          className={`px-2 py-0.5 rounded-full text-[10px] font-bold uppercase transition-colors ${
                            p.isActive
                              ? 'bg-emerald-100 text-emerald-800 dark:bg-emerald-950/40 dark:text-emerald-300'
                              : 'bg-slate-200 text-slate-600 dark:bg-white/10 dark:text-slate-400'
                          }`}
                        >
                          {p.isActive ? t('prod.active') : t('prod.inactive')}
                        </button>
                      </td>
                      <td className="py-3.5 px-4 text-right space-x-2">
                        <button
                          onClick={() => openEditModal(p)}
                          className="p-1.5 text-slate-600 hover:text-roseGold dark:text-slate-400 dark:hover:text-roseGold transition-colors rounded-lg hover:bg-slate-100 dark:hover:bg-white/5"
                          title={t('prod.edit')}
                          aria-label={t('prod.edit')}
                        >
                          <Edit2 className="w-4 h-4" />
                        </button>
                        <button
                          onClick={() => {
                            if (confirm(t('prod.confirmDelete').replace('{name}', p.name))) {
                              deleteMutation.mutate(p.id);
                            }
                          }}
                          className="p-1.5 text-slate-400 hover:text-red-500 transition-colors rounded-lg hover:bg-red-50 dark:hover:bg-red-950/30"
                          title={t('prod.delete')}
                          aria-label={t('prod.delete')}
                        >
                          <Trash2 className="w-4 h-4" />
                        </button>
                      </td>
                    </tr>
                  );
                })
              )}
            </tbody>
          </table>
        </div>
      </div>

      {/* Create / Edit Modal Dialog */}
      {isModalOpen && (
        <div className="fixed inset-0 z-50 flex items-center justify-center p-4">
          <div className="fixed inset-0 bg-black/60 backdrop-blur-sm" onClick={() => setIsModalOpen(false)} />

          <div className="relative w-full max-w-3xl bg-white dark:bg-[#16161C] rounded-2xl shadow-2xl border border-slate-200 dark:border-white/10 p-6 sm:p-8 max-h-[90dvh] overflow-y-auto z-10 space-y-6">
            <div className="flex justify-between items-center border-b border-slate-100 dark:border-white/10 pb-4 gap-3">
              <div>
                <h3 className="font-serif text-xl font-bold text-slate-900 dark:text-white">
                  {isPreviewMode
                    ? t('prod.previewTitle')
                    : editingProduct
                    ? t('prod.editTitle')
                    : t('prod.createTitle')}
                </h3>
                {isPreviewMode && (
                  <p className="text-[11px] text-slate-500 dark:text-slate-400">
                    {t('prod.previewDesc')}
                  </p>
                )}
              </div>

              <div className="flex items-center gap-2">
                <button
                  type="button"
                  onClick={() => setIsPreviewMode(!isPreviewMode)}
                  className={`px-3.5 py-2 rounded-xl text-xs font-semibold flex items-center gap-1.5 border transition-colors ${
                    isPreviewMode
                      ? 'bg-slate-900 dark:bg-white text-white dark:text-slate-900 border-transparent'
                      : 'bg-roseGold/10 text-roseGold border-roseGold/30 hover:bg-roseGold hover:text-white'
                  }`}
                >
                  {isPreviewMode ? (
                    <>
                      <ArrowLeft className="w-3.5 h-3.5" />
                      <span>{t('admin.backToEditor')}</span>
                    </>
                  ) : (
                    <>
                      <Eye className="w-3.5 h-3.5" />
                      <span>{t('admin.preview')}</span>
                    </>
                  )}
                </button>
                <button
                  onClick={() => setIsModalOpen(false)}
                  className="text-slate-400 hover:text-slate-600 dark:hover:text-white p-1.5 rounded-lg"
                >
                  <X className="w-5 h-5" />
                </button>
              </div>
            </div>

            {isPreviewMode ? (
              <div className="space-y-6">
                {(() => {
                  const previewImage =
                    formData.imageUrls[0] ||
                    'https://images.unsplash.com/photo-1522337360788-8b13dee7a37e?w=800';
                  const previewCategory =
                    categories.find((c) => c.id === formData.categoryId)?.name || t('prod.previewCategory');
                  const previewBrand =
                    brands.find((b) => b.id === formData.brandId)?.name || t('prod.previewBrand');
                  const previewTitle = formData.name || t('prod.previewName');
                  const previewShort =
                    formData.shortDescription || t('prod.previewShort');
                  const previewPrice = Number(formData.price) || 0;
                  const previewCompare = Number(formData.compareAtPrice) || 0;

                  return (
                    <div className="grid grid-cols-1 md:grid-cols-12 gap-6 items-start">
                      {/* Card Preview (5 cols) */}
                      <div className="md:col-span-5 space-y-2">
                        <span className="text-[10px] font-bold uppercase tracking-wider text-slate-400">
                          {t('prod.cardView')}
                        </span>
                        <div className="relative flex flex-col bg-lumina-50 dark:bg-charcoal-800/80 rounded-2xl border border-lumina-200/70 dark:border-white/10 overflow-hidden shadow-md">
                          <div className="absolute top-3 left-3 z-10 flex flex-col gap-1.5">
                            {formData.isBestSeller && (
                              <span className="px-2.5 py-0.5 bg-roseGold text-white text-[10px] font-bold uppercase tracking-wider rounded-full">
                                {t('product.bestseller')}
                              </span>
                            )}
                            {previewCompare > previewPrice && previewPrice > 0 && (
                              <span className="px-2.5 py-0.5 bg-charcoal-900 dark:bg-lumina-100 text-white dark:text-charcoal-900 text-[10px] font-semibold uppercase tracking-wider rounded-full">
                                {t('prod.save')} {Math.round(((previewCompare - previewPrice) / previewCompare) * 100)}%
                              </span>
                            )}
                          </div>
                          <div className="absolute top-3 right-3 z-10 p-2 rounded-full bg-white/85 dark:bg-charcoal-900/80 text-charcoal-600 dark:text-lumina-300">
                            <Heart className="w-4 h-4" />
                          </div>
                          <div className="aspect-[4/5] bg-lumina-100 dark:bg-charcoal-900 overflow-hidden">
                            <img
                              src={previewImage}
                              alt={previewTitle}
                              className="w-full h-full object-cover"
                            />
                          </div>
                          <div className="p-4 space-y-2">
                            <div className="flex justify-between text-[11px]">
                              <span className="font-semibold uppercase tracking-wider text-roseGold">
                                {previewBrand}
                              </span>
                              <span className="text-slate-400">{previewCategory}</span>
                            </div>
                            <h4 className="font-serif text-sm font-semibold text-slate-900 dark:text-white line-clamp-1">
                              {previewTitle}
                            </h4>
                            <p className="text-[11px] text-slate-500 dark:text-slate-400 line-clamp-1">
                              {previewShort}
                            </p>
                            <div className="pt-2 border-t border-slate-200/60 dark:border-white/10 flex items-center justify-between">
                              <div className="flex items-baseline gap-2">
                                <span className="text-sm font-bold text-slate-900 dark:text-white">
                                  {formatPrice(previewPrice)}
                                </span>
                                {previewCompare > previewPrice && (
                                  <span className="text-xs text-slate-400 line-through">
                                    {formatPrice(previewCompare)}
                                  </span>
                                )}
                              </div>
                              <span className="flex items-center gap-1 text-xs text-amber-500 font-semibold">
                                <Star className="w-3.5 h-3.5 fill-current" /> 5.0
                              </span>
                            </div>
                          </div>
                        </div>
                      </div>

                      {/* Detail Preview (7 cols) */}
                      <div className="md:col-span-7 space-y-2">
                        <span className="text-[10px] font-bold uppercase tracking-wider text-slate-400">
                          {t('prod.detailView')}
                        </span>
                        <div className="p-5 rounded-2xl bg-lumina-50 dark:bg-charcoal-900 border border-lumina-200/70 dark:border-white/10 space-y-4">
                          <div className="flex items-center justify-between text-[11px]">
                            <span className="font-bold uppercase tracking-widest text-roseGold">
                              {previewBrand}
                            </span>
                            <span className="font-mono text-slate-400">
                              SKU: {formData.sku || 'LB-NEW-001'}
                            </span>
                          </div>
                          <h2 className="font-serif text-2xl font-semibold text-slate-900 dark:text-white leading-snug">
                            {previewTitle}
                          </h2>
                          <div className="flex items-baseline gap-3">
                            <span className="font-serif text-2xl font-bold text-slate-900 dark:text-white">
                              {formatPrice(previewPrice)}
                            </span>
                            {previewCompare > previewPrice && (
                              <span className="text-sm text-slate-400 line-through">
                                {formatPrice(previewCompare)}
                              </span>
                            )}
                          </div>
                          <p className="text-xs text-slate-600 dark:text-slate-300 leading-relaxed">
                            {previewShort}
                          </p>
                          <div className="text-xs">
                            {formData.stockQuantity > 0 ? (
                              <span className="inline-flex items-center text-emerald-600 dark:text-emerald-400 font-medium">
                                <span className="w-2 h-2 rounded-full bg-emerald-500 mr-1.5" />
                                {t('prod.inStockUnits').replace('{n}', String(formData.stockQuantity))}
                              </span>
                            ) : (
                              <span className="inline-flex items-center text-red-500 font-medium">
                                {t('prod.outOfStock')}
                              </span>
                            )}
                          </div>
                          <div className="pt-2 border-t border-slate-200/60 dark:border-white/10">
                            <p className="text-[11px] font-semibold uppercase tracking-wider text-slate-500 mb-1">
                              {t('prod.description')}
                            </p>
                            <p className="text-xs text-slate-600 dark:text-slate-400 leading-relaxed line-clamp-4">
                              {formData.description || t('prod.previewLong')}
                            </p>
                          </div>
                          <button
                            type="button"
                            disabled
                            className="w-full py-3 rounded-full bg-charcoal-900 dark:bg-lumina-100 text-white dark:text-charcoal-900 text-xs font-semibold uppercase tracking-widest flex items-center justify-center gap-2 opacity-90"
                          >
                            <ShoppingBag className="w-4 h-4" />
                            <span>Add to Bag — {formatPrice(previewPrice)}</span>
                          </button>
                        </div>
                      </div>
                    </div>
                  );
                })()}

                <div className="flex justify-end space-x-3 pt-4 border-t border-slate-100 dark:border-white/10">
                  <button
                    type="button"
                    onClick={() => setIsPreviewMode(false)}
                    className="px-4 py-2 border border-slate-200 dark:border-white/10 text-slate-700 dark:text-slate-300 rounded-xl hover:bg-slate-100 dark:hover:bg-white/5 transition-colors text-xs font-medium"
                  >
                    {t('prod.continueEditing')}
                  </button>
                  <button
                    type="button"
                    onClick={handleFormSubmit}
                    disabled={createMutation.isPending || updateMutation.isPending}
                    className="px-6 py-2 bg-roseGold text-white rounded-xl text-xs font-semibold uppercase tracking-wider hover:bg-roseGold-dark disabled:opacity-50 transition-colors shadow-sm"
                  >
                    {editingProduct ? t('prod.saveUpdates') : t('prod.create')}
                  </button>
                </div>
              </div>
            ) : (
            <form onSubmit={handleFormSubmit} className="space-y-4 text-xs">
              {formError && (
                <div className="flex items-start gap-2.5 p-3 rounded-xl bg-red-50 dark:bg-red-500/10 border border-red-200 dark:border-red-500/30 text-red-700 dark:text-red-300 text-xs">
                  <AlertCircle className="w-4 h-4 flex-shrink-0 mt-0.5" />
                  <span>{formError}</span>
                </div>
              )}
              <div>
                <label className="block text-xs font-semibold text-slate-700 dark:text-slate-300 mb-1">
                  {t('prod.name')}
                </label>
                <input
                  type="text"
                  value={formData.name}
                  onChange={(e) => setFormData({ ...formData, name: e.target.value })}
                  required
                  placeholder="e.g. Celestial Radiance Peptide Serum"
                  className="w-full px-3.5 py-2.5 bg-slate-50 dark:bg-[#1C1C22] border border-slate-200 dark:border-white/10 text-slate-900 dark:text-white rounded-xl focus:outline-none focus:border-roseGold"
                />
              </div>

              <div className="grid grid-cols-2 gap-4">
                <div>
                  <div className="flex items-center justify-between mb-1">
                    <label className="block text-xs font-semibold text-slate-700 dark:text-slate-300">
                      {t('prod.sku')}
                    </label>
                    {!editingProduct && skuTouched && (
                      <button
                        type="button"
                        onClick={() => setSkuTouched(false)}
                        title={t('prod.skuUseGenerated')}
                        className="inline-flex items-center gap-1 text-[11px] font-semibold text-roseGold hover:underline"
                      >
                        <RefreshCw className="w-3 h-3" />
                        <span>{t('prod.skuUseGenerated')}</span>
                      </button>
                    )}
                  </div>
                  <div className="relative">
                    <input
                      type="text"
                      value={formData.sku}
                      onChange={(e) => {
                        setFormData({ ...formData, sku: e.target.value });
                        // Clearing the field hands it back to the system.
                        setSkuTouched(!editingProduct && e.target.value.trim() !== '');
                        if (formError) setFormError(null);
                      }}
                      required={!!editingProduct}
                      disabled={!!editingProduct?.isSkuLocked}
                      placeholder={t('prod.skuAuto')}
                      className="w-full px-3.5 py-2.5 pr-9 bg-slate-50 dark:bg-[#1C1C22] border border-slate-200 dark:border-white/10 text-slate-900 dark:text-white rounded-xl uppercase font-mono disabled:opacity-60 disabled:cursor-not-allowed"
                    />
                    {editingProduct?.isSkuLocked ? (
                      <Lock className="w-3.5 h-3.5 text-slate-400 absolute right-3 top-3" />
                    ) : (
                      !editingProduct && !skuTouched && isFetchingSku && (
                        <Loader2 className="w-3.5 h-3.5 text-slate-400 absolute right-3 top-3 animate-spin" />
                      )
                    )}
                  </div>
                  {(editingProduct?.isSkuLocked || !editingProduct) && (
                    <p className="mt-1 text-[11px] text-slate-500 dark:text-slate-400">
                      {editingProduct ? t('prod.skuLockedHint') : t('prod.skuAutoHint')}
                    </p>
                  )}
                </div>

                <div>
                  <label className="block text-xs font-semibold text-slate-700 dark:text-slate-300 mb-1">
                    {editingProduct ? t('prod.stock') : t('prod.startingStock')}
                  </label>
                  <NumberInput
                    min={0}
                    value={formData.stockQuantity}
                    onValueChange={(n) => setFormData((prev) => ({ ...prev, stockQuantity: n }))}
                    required={!editingProduct}
                    disabled={!!editingProduct}
                    className="w-full px-3.5 py-2.5 bg-slate-50 dark:bg-[#1C1C22] border border-slate-200 dark:border-white/10 text-slate-900 dark:text-white rounded-xl disabled:opacity-60 disabled:cursor-not-allowed"
                  />
                  {editingProduct && (
                    <p className="mt-1 text-[11px] text-slate-500 dark:text-slate-400">
                      {t('prod.stockHint')}
                    </p>
                  )}
                </div>
              </div>

              <div className="grid grid-cols-1 sm:grid-cols-3 gap-4">
                <div>
                  <label className="block text-xs font-semibold text-slate-700 dark:text-slate-300 mb-1">
                    {t('prod.sellingPrice')}
                  </label>
                  <NumberInput
                    min={0}
                    step="0.01"
                    value={formData.price}
                    onValueChange={(n) => setFormData((prev) => ({ ...prev, price: n }))}
                    required
                    className="w-full px-3.5 py-2.5 bg-slate-50 dark:bg-[#1C1C22] border border-slate-200 dark:border-white/10 text-slate-900 dark:text-white rounded-xl font-bold"
                  />
                </div>
                <div>
                  <label className="block text-xs font-semibold text-slate-700 dark:text-slate-300 mb-1">
                    {t('prod.costPrice')}
                  </label>
                  <NumberInput
                    min={0}
                    step="0.01"
                    value={formData.costPrice}
                    onValueChange={(n) => setFormData((prev) => ({ ...prev, costPrice: n }))}
                    required
                    className="w-full px-3.5 py-2.5 bg-slate-50 dark:bg-[#1C1C22] border border-slate-200 dark:border-white/10 text-slate-900 dark:text-white rounded-xl"
                  />
                </div>
                <div>
                  <label className="block text-xs font-semibold text-slate-700 dark:text-slate-300 mb-1">
                    {t('prod.compareAt')}
                  </label>
                  <NumberInput
                    min={0}
                    step="0.01"
                    emptyWhenZero
                    value={formData.compareAtPrice}
                    onValueChange={(n) => setFormData((prev) => ({ ...prev, compareAtPrice: n }))}
                    className="w-full px-3.5 py-2.5 bg-slate-50 dark:bg-[#1C1C22] border border-slate-200 dark:border-white/10 text-slate-900 dark:text-white rounded-xl"
                  />
                </div>
              </div>

              <div className="grid grid-cols-2 gap-4">
                <div>
                  <label className="block text-xs font-semibold text-slate-700 dark:text-slate-300 mb-1">
                    {t('prod.category')}
                  </label>
                  <select
                    value={formData.categoryId}
                    onChange={(e) => setFormData({ ...formData, categoryId: Number(e.target.value) })}
                    className="w-full px-3.5 py-2.5 bg-slate-50 dark:bg-[#1C1C22] border border-slate-200 dark:border-white/10 text-slate-900 dark:text-white rounded-xl font-medium"
                  >
                    {categories.map((c) => (
                      <option key={c.id} value={c.id}>{c.name}</option>
                    ))}
                  </select>
                </div>

                <div>
                  <label className="block text-xs font-semibold text-slate-700 dark:text-slate-300 mb-1">
                    {t('prod.brand')}
                  </label>
                  <select
                    value={formData.brandId}
                    onChange={(e) => setFormData({ ...formData, brandId: Number(e.target.value) })}
                    className="w-full px-3.5 py-2.5 bg-slate-50 dark:bg-[#1C1C22] border border-slate-200 dark:border-white/10 text-slate-900 dark:text-white rounded-xl font-medium"
                  >
                    {brands.map((b) => (
                      <option key={b.id} value={b.id}>{b.name}</option>
                    ))}
                  </select>
                </div>
              </div>

              <div>
                <label className="block text-xs font-semibold text-slate-700 dark:text-slate-300 mb-1">
                  {t('prod.shortDesc')}
                </label>
                <input
                  type="text"
                  value={formData.shortDescription}
                  onChange={(e) => setFormData({ ...formData, shortDescription: e.target.value })}
                  placeholder={t('prod.shortDescPlaceholder')}
                  className="w-full px-3.5 py-2.5 bg-slate-50 dark:bg-[#1C1C22] border border-slate-200 dark:border-white/10 text-slate-900 dark:text-white rounded-xl"
                />
              </div>

              <div>
                <div className="flex items-center justify-between mb-1">
                  <label className="block text-xs font-semibold text-slate-700 dark:text-slate-300">
                    {t('prod.fullDesc')}
                  </label>
                  <button
                    type="button"
                    onClick={handleGenerateDescription}
                    disabled={describeMutation.isPending}
                    title={t('prod.aiGenerate')}
                    aria-label={t('prod.aiGenerate')}
                    className="inline-flex items-center gap-1 px-2 py-1 rounded-lg text-[11px] font-semibold text-roseGold hover:bg-roseGold/10 disabled:opacity-60 disabled:cursor-wait transition-colors"
                  >
                    {describeMutation.isPending ? (
                      <Loader2 className="w-3.5 h-3.5 animate-spin" />
                    ) : (
                      <Sparkles className="w-3.5 h-3.5" />
                    )}
                    <span>
                      {describeMutation.isPending ? t('prod.aiGenerating') : t('prod.aiGenerate')}
                    </span>
                  </button>
                </div>
                <textarea
                  value={formData.description}
                  onChange={(e) => setFormData({ ...formData, description: e.target.value })}
                  rows={5}
                  disabled={describeMutation.isPending}
                  placeholder={t('prod.fullDescPlaceholder')}
                  className="w-full px-3.5 py-2.5 bg-slate-50 dark:bg-[#1C1C22] border border-slate-200 dark:border-white/10 text-slate-900 dark:text-white rounded-xl disabled:opacity-60"
                />
                {aiWritten && (
                  <p className="mt-1 text-[11px] text-slate-500 dark:text-slate-400 flex items-center gap-1">
                    <Sparkles className="w-3 h-3 text-roseGold" />
                    {t('prod.aiHint')}
                  </p>
                )}
              </div>

              <div>
                <label className="block text-xs font-semibold text-slate-700 dark:text-slate-300 mb-1">
                  {t('prod.imageUrl')}
                </label>
                <input
                  type="url"
                  value={formData.imageUrls[0] || ''}
                  onChange={(e) => setFormData({ ...formData, imageUrls: [e.target.value] })}
                  placeholder="https://images.unsplash.com/..."
                  className="w-full px-3.5 py-2.5 bg-slate-50 dark:bg-[#1C1C22] border border-slate-200 dark:border-white/10 text-slate-900 dark:text-white rounded-xl font-mono text-[11px]"
                />
              </div>

              <div className="flex space-x-6 pt-2">
                <label className="flex items-center space-x-2 cursor-pointer text-slate-700 dark:text-slate-300">
                  <input
                    type="checkbox"
                    checked={formData.isFeatured}
                    onChange={(e) => setFormData({ ...formData, isFeatured: e.target.checked })}
                    className="rounded text-roseGold focus:ring-roseGold"
                  />
                  <span>{t('prod.featured')}</span>
                </label>
                <label className="flex items-center space-x-2 cursor-pointer text-slate-700 dark:text-slate-300">
                  <input
                    type="checkbox"
                    checked={formData.isBestSeller}
                    onChange={(e) => setFormData({ ...formData, isBestSeller: e.target.checked })}
                    className="rounded text-roseGold focus:ring-roseGold"
                  />
                  <span>{t('prod.bestseller')}</span>
                </label>
              </div>

              <div className="flex justify-end space-x-3 pt-4 border-t border-slate-100 dark:border-white/10">
                <button
                  type="button"
                  onClick={() => setIsModalOpen(false)}
                  className="px-4 py-2 border border-slate-200 dark:border-white/10 text-slate-700 dark:text-slate-300 rounded-xl hover:bg-slate-100 dark:hover:bg-white/5 transition-colors"
                >
                  {t('common.cancel')}
                </button>
                <button
                  type="button"
                  onClick={() => setIsPreviewMode(true)}
                  className="px-4 py-2 border border-roseGold/40 text-roseGold rounded-xl hover:bg-roseGold/10 transition-colors flex items-center gap-1.5 font-semibold"
                >
                  <Eye className="w-3.5 h-3.5" />
                  <span>{t('admin.preview')}</span>
                </button>
                <button
                  type="submit"
                  disabled={createMutation.isPending || updateMutation.isPending}
                  className="px-6 py-2 bg-roseGold text-white rounded-xl font-semibold uppercase tracking-wider hover:bg-roseGold-dark disabled:opacity-50 transition-colors shadow-sm"
                >
                  {editingProduct ? t('prod.saveUpdates') : t('prod.create')}
                </button>
              </div>
            </form>
            )}
          </div>
        </div>
      )}
    </div>
  );
};
