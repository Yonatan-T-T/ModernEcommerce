# Improvement Plan — Lumina Beauty

_Audit date: 2026-12-09 · Branch audited: `main` @ `a29ca76`_

Effort: **S** < ½ day · **M** ½–2 days · **L** > 2 days.
Priority: **P0** bugs / security / data integrity · **P1** performance / reliability · **P2** refactors / features.

---

## 1. Baseline (Phase 1)

| Area | Finding |
|---|---|
| Stack | .NET 8 Clean Architecture (Domain / Application / Infrastructure / API), EF Core 8 + **SQLite**, JWT auth. React 18 + TS + Vite + Tailwind, Redux Toolkit, TanStack Query. |
| Schema management | **No EF migrations.** `DbInitializer.SeedAsync` calls `EnsureCreatedAsync()` and then hand-written `CREATE TABLE IF NOT EXISTS` / `EnsureColumnExistsAsync` ALTERs ([DbInitializer.cs:13-80](backend/src/LuminaBeauty.Infrastructure/Persistence/DbInitializer.cs:13)). |
| Backend build | ✅ `dotnet build backend/LuminaBeauty.sln` — 0 errors, 0 code warnings. |
| Frontend typecheck | ✅ `npx tsc --noEmit` — clean. |
| Lint | ❌ No linter configured (no ESLint in frontend, no analyzers / `.editorconfig` in backend). |
| Tests | ❌ **No test projects or test files exist at all** (backend or frontend). |
| Dependency audit (npm) | ⚠️ 3 vulns (2 high): `react-router-dom` 6.x (open-redirect / ReDoS advisories), `zod` 3.x (memory exhaustion). Fixes are major-version bumps. |
| Dependency audit (NuGet) | ⚠️ High-severity transitive: `System.Text.Json 8.0.4`, `Microsoft.Extensions.Caching.Memory 8.0.0`, `SQLitePCLRaw.lib.e_sqlite3 2.1.6`. Fixable by bumping EF Core / ASP.NET packages to latest 8.0.x patch. |
| Local env | Machine has SDK 9 and 11-rc; ASP.NET 8 runtime present, so the app runs. No `global.json` pins the SDK. |

---

## 2. Findings (Phase 2)

### A. Inventory correctness

| # | Finding | Location | Impact | Risk of fix | Effort |
|---|---|---|---|---|---|
| A1 | **Overselling race (lost update).** Stock is read, checked in memory, decremented, then saved with a plain `UPDATE … SET StockQuantity = @new`. No transaction, no concurrency token, no conditional update. Two concurrent checkouts for the last unit both pass the check and both succeed; final stock is wrong (one decrement lost) and >1 unit is sold. Same pattern in POS sales and admin adjustments. | [OrderService.cs:91-140](backend/src/LuminaBeauty.Application/Services/OrderService.cs:91), [OrderService.cs:338-386](backend/src/LuminaBeauty.Application/Services/OrderService.cs:338), [InventoryService.cs:77-164](backend/src/LuminaBeauty.Application/Services/InventoryService.cs:77) | **Critical** — overselling, stock drift | Medium (touches checkout) | M |
| A2 | **Product edit overwrites live stock.** `UpdateProductAsync` writes `product.StockQuantity = request.StockQuantity` from the admin form. Any order placed between opening and saving the form is silently "un-sold"; no `InventoryTransaction` is written. | [ProductService.cs:377](backend/src/LuminaBeauty.Application/Services/ProductService.cs:377) | High — stock drift, broken audit trail | Medium (UI contract) | S–M |
| A3 | **Product edit deletes and recreates all variants.** `RemoveRange(product.Variants)` + re-add gives every variant a new Id. Variants referenced by `OrderItems`, `InventoryTransactions`, `CartItems`, `StockVerifications` either block the save (FK error → 500) or lose their link; variant stock is overwritten from the form (same as A2). | [ProductService.cs:398-420](backend/src/LuminaBeauty.Application/Services/ProductService.cs:398) | High — edit fails or history orphaned | Medium | M |
| A4 | **Deleting a product cascades away its audit trail.** `InventoryTransaction → Product` is `OnDelete(Cascade)`; same for `StockVerifications`. The "immutable" audit log is destroyed. (Delete is blocked anyway if the product has orders, via `OrderItem` Restrict, so this mostly hits never-sold items.) | [ApplicationDbContext.cs:143-146](backend/src/LuminaBeauty.Infrastructure/Persistence/ApplicationDbContext.cs:143) | Medium | Low | S |
| A5 | **Inactive variants are purchasable.** `variant.IsActive` is never checked in order creation or POS. | [OrderService.cs:113](backend/src/LuminaBeauty.Application/Services/OrderService.cs:113), [OrderService.cs:360](backend/src/LuminaBeauty.Application/Services/OrderService.cs:360) | Medium | Low | S |
| A6 | **Product with variants can be bought without picking a variant.** If `ProductVariantId` is omitted, stock is deducted from `Product.StockQuantity` (normally unused for variant products) at the base price. | [OrderService.cs:131-140](backend/src/LuminaBeauty.Application/Services/OrderService.cs:131) | Medium | Low | S |
| A7 | **Denied restock verification doesn't reverse anything.** Stock is added immediately; a Sales "Deny" only records a comment. Either document as intended or make it hold/reverse the stock. | [InventoryService.cs:268](backend/src/LuminaBeauty.Application/Services/InventoryService.cs:268) | Medium — product decision | Medium | M |
| A8 | No reservation on cart/checkout (stock taken only at order). Acceptable for the current flow, but no stock re-check feedback until submit. | — | Low | — | — |
| A9 | `QuantityAfter` in the audit trail reflects the in-memory value, so under A1 it can be wrong. Fixed as a side effect of A1. | [OrderService.cs:258-283](backend/src/LuminaBeauty.Application/Services/OrderService.cs:258) | Medium | — | — |
| A10 | No DB `CHECK (StockQuantity >= 0)` constraint as a last line of defence. | schema | Medium | Needs schema change | S |

### B. Orders & payments

| # | Finding | Location | Impact | Risk | Effort |
|---|---|---|---|---|---|
| B1 | **No order state machine.** Admin can move any status to any other. **Cancelled → Processing/Shipped/Delivered does not re-deduct stock**, so cancel-then-reactivate inflates inventory and coupon usage. Delivered → Pending etc. also allowed. | [OrderService.cs:608-692](backend/src/LuminaBeauty.Application/Services/OrderService.cs:608) | **High** — inventory inflation, bad reporting | Low–Medium | S |
| B2 | **Idempotency key not enforced in DB.** `ClientRequestId` is checked with a SELECT, then inserted — no unique index. Two concurrent double-submits both create orders (and both deduct stock). The frontend does send a key ([CheckoutPage.tsx:57](frontend/src/pages/CheckoutPage.tsx:57)), so the design is right; the guarantee is missing. Also a key reused by a different user returns *that user's* order (PII leak). | [OrderService.cs:66-75](backend/src/LuminaBeauty.Application/Services/OrderService.cs:66) | High | Needs unique index | S |
| B3 | **Coupon usage race.** `TimesUsed` read-check-increment without concurrency → usage limit and "one per customer" can be exceeded under concurrency. | [OrderService.cs:198-221](backend/src/LuminaBeauty.Application/Services/OrderService.cs:198) | Medium | Low | S |
| B4 | **Coupon logic duplicated 3×** (online order, POS, validate endpoint) and already diverged: POS skips the once-per-customer check; validate endpoint vs. order path compute independently. | [OrderService.cs:165-223](backend/src/LuminaBeauty.Application/Services/OrderService.cs:165), [OrderService.cs:417-449](backend/src/LuminaBeauty.Application/Services/OrderService.cs:417), [CouponService.cs:97-195](backend/src/LuminaBeauty.Application/Services/CouponService.cs:97) | Medium | Low | S |
| B5 | **Payment is simulated** — every online order is marked `Paid` instantly, including `CashOnDelivery`. No gateway, no webhooks (so no webhook idempotency to fix yet). COD orders should start `Pending`. | [OrderService.cs:240](backend/src/LuminaBeauty.Application/Services/OrderService.cs:240) | Medium — misleading revenue | **Payment logic — needs your decision** | S |
| B6 | **No refunds / partial refunds.** Admin can set `PaymentStatus=Refunded` freely with no amount, no stock return, no link to cancellation. | [OrderService.cs:675](backend/src/LuminaBeauty.Application/Services/OrderService.cs:675) | Medium | Payment logic | L |
| B7 | Money: `decimal` everywhere ✅ (no floats). But SQLite stores `decimal` as TEXT, so DB-side `SUM`/`ORDER BY` don't work (code works around it with client-side eval and a `(double)` cast for sort). Rounding: percentage discount rounded to 2 dp ✅; shipping rounded to whole units; `MaxDiscountAmount` not rounded (fine). | [ProductService.cs:105](backend/src/LuminaBeauty.Application/Services/ProductService.cs:105) | Low | — | — |
| B8 | Order numbers use 6 hex chars (16.7M/day). Tracking endpoint is anonymous and rate-limited (25/min/IP) and redacts PII for non-owners ✅ but still returns customer name + items. | [OrdersController.cs:84-109](backend/src/LuminaBeauty.API/Controllers/OrdersController.cs:84) | Low | Low | S |
| B9 | Cancellation stock restore + coupon decrement run without a transaction and against a stale read (same class as A1). | [OrderService.cs:618-672](backend/src/LuminaBeauty.Application/Services/OrderService.cs:618) | Medium | Low | S (with A1) |

### C. Security

| # | Finding | Location | Impact | Risk | Effort |
|---|---|---|---|---|---|
| C1 | **JWT signing secret committed** in `appsettings.json`, plus two different hard-coded fallbacks in code (and they don't match each other). Anyone with repo access can mint Admin tokens. | [appsettings.json:12](backend/src/LuminaBeauty.API/appsettings.json:12), [Program.cs:71](backend/src/LuminaBeauty.API/Program.cs:71), [JwtTokenService.cs:22](backend/src/LuminaBeauty.Infrastructure/Services/JwtTokenService.cs:22) | **Critical** in any deployed env | Low (needs env var) | S |
| C2 | **Seeded demo accounts with known passwords** (`Admin123!`, `Sales123!`, `Customer123!`) are created in every environment, including Production. | [DbInitializer.cs:92-173](backend/src/LuminaBeauty.Infrastructure/Persistence/DbInitializer.cs:92) | **Critical** if deployed | Low | S |
| C3 | **Deactivated users / role changes keep working for 24h.** Token is validated only by signature + revocation list; `IsActive` and `Role` are never re-checked. Revocation list is in-memory (lost on restart, not shared across instances). | [Program.cs:94-109](backend/src/LuminaBeauty.API/Program.cs:94), [TokenRevocationService.cs](backend/src/LuminaBeauty.Infrastructure/Services/TokenRevocationService.cs) | Medium | Low | S |
| C4 | **Anonymous review spam / rating manipulation.** `POST /api/reviews` has no `[Authorize]` and no rate-limit policy (comment in Program.cs says reviews are "strict" but the attribute is missing); reviews are auto-approved and immediately change `Product.Rating`. | [ReviewsController.cs:23](backend/src/LuminaBeauty.API/Controllers/ReviewsController.cs:23), [ReviewAndCustomerServices.cs:78](backend/src/LuminaBeauty.Application/Services/ReviewAndCustomerServices.cs:78) | Medium | Low (API behaviour change) | S |
| C5 | `POST /api/coupons/validate` is anonymous with only the global limit → coupon code enumeration. | [CouponsController.cs:43](backend/src/LuminaBeauty.API/Controllers/CouponsController.cs:43) | Low–Medium | Low | S |
| C6 | Sales role can set any `CustomUnitPrice` (incl. 0) on POS sales with no cap/approval/audit flag. | [OrderService.cs:388-395](backend/src/LuminaBeauty.Application/Services/OrderService.cs:388) | Medium — insider risk; product decision | Low | S |
| C7 | Input validation is ad-hoc (no `[Required]`/`[MaxLength]`/FluentValidation despite README claiming FluentValidation). E.g. `CustomerEmail` unvalidated; no length caps on notes, review text, address fields. `InputSafety.ContainsDangerousMarkup` is a blacklist — fine as defence-in-depth since React escapes output. | DTOs | Medium | Low | M |
| C8 | Rate limiting keys on `RemoteIpAddress`; behind a reverse proxy everyone shares one bucket (no `ForwardedHeaders`). | [Program.cs:115-162](backend/src/LuminaBeauty.API/Program.cs:115) | Medium in prod | Low | S |
| C9 | JWT stored in `localStorage` (XSS → token theft). CSRF not applicable while using bearer headers. Acceptable for now; note for later. | [client.ts:12](frontend/src/api/client.ts:12) | Low | High (auth redesign) | L |
| C10 | Dependency vulns (see Baseline). NuGet ones are patch bumps (safe); npm ones are major bumps (react-router 7, zod 4). | — | Medium | NuGet low / npm medium | S / M |
| C11 | No HTTPS redirection; `X-XSS-Protection` is deprecated; no CSP. | [Program.cs:199-219](backend/src/LuminaBeauty.API/Program.cs:199) | Low | Low | S |
| ✅ | Authorization coverage reviewed for every controller: admin/staff endpoints are correctly role-gated; cost/profit fields are redacted for non-admins; owner checks on `GET /orders/{id}`. Upload endpoint validates extension + magic bytes and renames files. No raw SQL built from user input (only constant DDL). | — | — | — | — |

### D. Data layer

| # | Finding | Location | Impact | Risk | Effort |
|---|---|---|---|---|---|
| D1 | **No migrations** — schema evolves via `EnsureCreated` + hand-written idempotent DDL. Not reversible, no history, easy to drift. Phase-4 rule "DB changes through reversible migrations" can't be met without adopting EF migrations (baseline migration for existing DBs). | [DbInitializer.cs:13](backend/src/LuminaBeauty.Infrastructure/Persistence/DbInitializer.cs:13) | High (maintainability) | **Medium — needs your decision** | M |
| D2 | Missing indexes: `Orders.ClientRequestId` (unique, see B2), `Orders.CustomerEmail`, `Orders.CreatedAt`, `Orders.Status`, `Orders.SalesChannel`, `InventoryTransactions(ProductId, CreatedAt)`, `Reviews(ProductId, IsApproved)`, `CartItems.UserId`, `StockVerifications(Status, SubmittedAt)`. | ApplicationDbContext | Medium | Low | S |
| D3 | Missing FK configs for `OrderItem.ProductVariantId`, `InventoryTransaction.ProductVariantId`, `CartItem`(configured only in raw SQL). Defaults to client-set-null → DB-level NO ACTION, which is what makes A3 throw. | ApplicationDbContext | Medium | Low | S |
| D4 | No max lengths on any string column. | entities | Low (SQLite) | Low | S |
| D5 | Unbounded `pageSize` on paged endpoints (`?pageSize=1000000`). | [OrdersController.cs:133](backend/src/LuminaBeauty.API/Controllers/OrdersController.cs:133), [ProductService.cs:114](backend/src/LuminaBeauty.Application/Services/ProductService.cs:114), [InventoryController.cs:65](backend/src/LuminaBeauty.API/Controllers/InventoryController.cs:65) | Medium (DoS) | Low | S |
| D6 | Unpaginated lists: `GetUserOrdersAsync`, `GetAllCustomersAsync` (loads every order of every customer), `GetInventoryOverviewAsync`. | [OrderService.cs:573](backend/src/LuminaBeauty.Application/Services/OrderService.cs:573), [ReviewAndCustomerServices.cs:135](backend/src/LuminaBeauty.Application/Services/ReviewAndCustomerServices.cs:135) | Medium | Low | S |
| D7 | Order loop issues one query per line item (N+1); audit-trail loop calls `FindAsync` per item (tracked, so cheap, but redundant). | [OrderService.cs:84-94](backend/src/LuminaBeauty.Application/Services/OrderService.cs:84) | Low | Low | S |
| D8 | Cart sync loads **all active product ids** to validate; variant id not validated against product. | [ReviewAndCustomerServices.cs:220-240](backend/src/LuminaBeauty.Application/Services/ReviewAndCustomerServices.cs:220) | Low | Low | S |

### E. Performance

| # | Finding | Location | Impact | Effort |
|---|---|---|---|---|
| E1 | Analytics dashboard loads **every non-cancelled order with items** into memory on each request. | [AnalyticsService.cs:24-33](backend/src/LuminaBeauty.Application/Services/AnalyticsService.cs:24) | High as data grows | M |
| E2 | Catalog search: `ToLower().Contains()` across 6 columns incl. `Description` → full scan; fine at demo scale, consider FTS5 later. | [ProductService.cs:45-55](backend/src/LuminaBeauty.Application/Services/ProductService.cs:45) | Low now | M |
| E3 | No caching for categories/brands/config/featured products (`IMemoryCache` is registered but only used for revocation). | — | Low | S |
| E4 | Uploaded images served as-is (no resizing/thumbnails, no cache headers on `/uploads`). | [FileStorageService.cs](backend/src/LuminaBeauty.Infrastructure/Services/FileStorageService.cs) | Low–Medium | M |
| E5 | Frontend: routes are already lazy-loaded ✅. Main chunk 348 KB + vendor 164 KB (pre-gzip) — acceptable. | dist | Low | — |

### F. Code quality

| # | Finding | Location | Effort |
|---|---|---|---|
| F1 | `CreateOrderAsync` and `CreateInStoreSaleAsync` are ~80% duplicated (item pricing, stock deduction, coupon, audit). Root cause of B4 divergence. | OrderService.cs | M |
| F2 | Hard-coded defaults duplicated (shipping 10000/400 in 3 places; JWT fallbacks in 2). | — | S |
| F3 | Roles and statuses as magic strings (`"Admin"`, `"InStore"`, `"Restock"`). | — | S |
| F4 | Swallowed exception in `MapToDto` (`catch { }`); no structured logging in services. | [OrderService.cs:745](backend/src/LuminaBeauty.Application/Services/OrderService.cs:745) | S |
| F5 | Unhandled `DbUpdateException` (e.g. unique SKU race) returns generic 500 instead of 409. | ExceptionHandlingMiddleware | S |
| F6 | README claims FluentValidation/CQRS that aren't present. | README.md | S |
| F7 | No `global.json`; builds with whatever SDK is installed (currently 11-rc preview). | — | S |

### G. Testing

| # | Finding | Effort |
|---|---|---|
| G1 | **Zero tests.** Highest-value first: checkout stock deduction & overselling, concurrent orders, cancellation restock, status transitions, coupon rules, idempotency, role/ownership checks on order endpoints. Proposed: `backend/tests/LuminaBeauty.Application.Tests` (xUnit + EF Core SQLite in-memory, so behaviour matches prod DB) and later an API integration project with `WebApplicationFactory`. | M |
| G2 | No ESLint/Prettier on frontend; no CI. | S |

### H. Features / UX gaps

| # | Finding | Effort |
|---|---|---|
| H1 | Low-stock alerts exist (notifications) ✅; no per-variant reorder point / reorder quantity, no supplier / purchase-order flow. | M |
| H2 | No bulk CSV import/export for products & stock. | M |
| H3 | No inventory reports (stock valuation over time, movement report export). | M |
| H4 | Multi-warehouse: not modelled (single stock number). Only needed if you run more than one location. | L |
| H5 | Review moderation queue (pairs with C4). | S |
| H6 | Accessibility not audited (icon-only buttons, modal focus traps) — worth a pass. | M |

### I. UI/UX and wording (added 2026-12-09)

Lumina Beauty is a **reseller**: it sells products from many brands made in different countries. Much of the copy is written as if Lumina makes its own products in Paris. Those claims can't be true for every product, and some (certifications, dermatologist testing) are factual claims about third-party goods.

| # | Finding | Location | Impact | Effort |
|---|---|---|---|---|
| I1 | **Checkout starts pre-filled with a fake Bole address** and, for users without a saved phone, wallet number `+251 91 123 4567`. A rushed customer can submit an order to that address. | [CheckoutPage.tsx:41-49](frontend/src/pages/CheckoutPage.tsx:41) | **High**: wrong deliveries | S |
| I2 | **Copy describes Lumina as the maker** (Grasse/Paris formulation, Parisian dermatologists, "Lumina formulas", ateliers, hand-crafted small batches) and makes site-wide certification claims (Leaping Bunny cruelty-free, dermatologist tested, hypoallergenic, 100% authentic). None of these can be guaranteed for every resold product. See I2 table below. | translations.ts, Footer.tsx, MobileHomeView.tsx, OrderTrackingPage.tsx, HomePage.tsx, index.html, AiGuidedQuiz.tsx, admin pages | **High**: misleading claims to customers | S (copy) + M (per-product fields) |
| I3 | Checkout says "A Telebirr PIN prompt will be pushed to your phone", but no payment provider is called (see B5). | [CheckoutPage.tsx:395](frontend/src/pages/CheckoutPage.tsx:395) | High: false promise | S |
| I4 | Address form uses US placeholders ("742 Evergreen Terrace", "Beverly Hills", "CA 90210") and requires a postal code. Addis Ababa addresses work by sub-city, woreda and landmark. | [CheckoutPage.tsx:227-270](frontend/src/pages/CheckoutPage.tsx:227) | Medium | S |
| I5 | Staff screens (POS, sales history, all admin pages, 404) don't use translations; English only. | pages/sales, pages/admin | Medium | M |
| I6 | Demo-login buttons always shown in the sign-in dialog, even though the backend now seeds demo accounts in Development only. | [AuthModal.tsx:140](frontend/src/components/common/AuthModal.tsx:140) | Medium | S |
| I7 | Luxury jargon in English labels ("Formulation" 27×, "Atelier", "Ritual", "Haute", "Add to Bag"); Amharic uses ቦርሳ (handbag) for the cart. | translations.ts, pages | Medium: harder for second-language readers | S |
| I8 | Readability: 136 uses of 9–10px text; no Ethiopic web font loaded (Amharic falls back to the device font); `<html lang>` stays `en` in Amharic mode; ~6 of 181 buttons have `aria-label`. | index.html, components | Medium | M |

**I2 replacements** (store-level copy describes what the *store* does; product-level facts move to each product):

| Key / place | Now | English | Amharic |
|---|---|---|---|
| `home.heroBadge` | Haute Parfumerie & Botanical Alchemy | Skincare, makeup and fragrance from brands you know | ከታወቁ ብራንዶች የቆዳ እንክብካቤ፣ ሜካፕ እና ሽቶዎች |
| `home.heroSubtitle` | Formulated in Grasse and Paris with … | Shop skincare, makeup and fragrance from international brands, delivered in Addis Ababa. | ከዓለም አቀፍ ብራንዶች የቆዳ እንክብካቤ፣ ሜካፕ እና ሽቶ ይግዙ፤ አዲስ አበባ ውስጥ እናደርሳለን። |
| `home.disciplineSubtitle` | Each category represents years of clinical formulation … | Browse by product type. | በምርት አይነት ይፈልጉ። |
| `home.ritualTitle` | The Lumina Four-Step Cellular Ritual | A simple 4-step skincare routine | ቀላል ባለ 4 ደረጃ የቆዳ እንክብካቤ |
| `home.ritualSubtitle` | Developed in collaboration with Parisian dermatologists … | A common order for using skincare products. Check each product's label for directions. | የቆዳ እንክብካቤ ምርቶችን የመጠቀሚያ የተለመደ ቅደም ተከተል። ለትክክለኛ አጠቃቀም የእያንዳንዱን ምርት መለያ ይመልከቱ። |
| `home.statCruelty`, `footer.pillar4*` | Cruelty-Free / 100% Leaping Bunny certified | Remove site-wide; show per product only where the brand states it | ከድረ-ገጹ ያስወግዱ፤ ብራንዱ ባረጋገጠበት ምርት ላይ ብቻ ያሳዩ |
| `footer.pillar1*` | Active Molecular Purity / Clinical actives & rare botanical oils | Many brands, one place / Skincare, makeup and fragrance | ብዙ ብራንዶች በአንድ ቦታ / የቆዳ እንክብካቤ፣ ሜካፕ እና ሽቶ |
| `footer.pillar3*` | Dermatologist Tested / Hypoallergenic … | Ingredients listed / Full ingredient list on every product page | ንጥረ ነገሮች ተዘርዝረዋል / በእያንዳንዱ ምርት ገጽ ሙሉ ዝርዝር |
| `product.authentic`, MobileHomeView "100% Authentic" | 100% Authentic & Dermatologist Tested | Only if true: "Bought from authorized distributors" (ከተፈቀደላቸው አከፋፋዮች የተገዛ). Otherwise remove. **Needs owner confirmation.** | |
| `footer.aboutDesc` | Crafted in limited small-batch formulations … Parisian couture … | Lumina Beauty sells skincare, makeup and fragrance from international brands in Ethiopia. | ሉሚና ቢዩቲ የዓለም አቀፍ ብራንዶችን የቆዳ እንክብካቤ፣ ሜካፕ እና ሽቶ ምርቶች በኢትዮጵያ ይሸጣል። |
| `catalog.subtitle`-type line 153 | … cellular peptide elixirs and Parisian pigments | Browse all products by brand, category and skin type. | ሁሉንም ምርቶች በብራንድ፣ በምድብ እና በቆዳ አይነት ይመልከቱ። |
| `tracking.step1Desc` / `step2Desc` (+ hard-coded in OrderTrackingPage.tsx:52-53, 68) | Ritual registered in atelier / Hand-crafted & packed | Order received / Being packed | ትዕዛዙ ደርሷል / በመታሸግ ላይ |
| `skinAi.subtitle` (line 311) | … dermatologist-tested Lumina formulas … | Get matched to products from the brands we stock, with a short reason for each. | ካሉን ብራንዶች ለቆዳዎ የሚስማሙ ምርቶችን ከአጭር ምክንያት ጋር ያግኙ። |
| `catalog.brand`, admin "Beauty Houses & Ateliers", "Atelier Bio", AdminProductsPage fallback `'Lumina Atelier'` | Brand / Atelier | Brand | ብራንድ |
| AdminOrdersPage status label | Processing (Hand-packaging in Atelier) | Processing (being packed) | በዝግጅት ላይ |
| AdminInventoryPage placeholder | Received Paris Atelier freight batch #402 | e.g. Received shipment from supplier, invoice #402 | ለምሳሌ ከአቅራቢ የደረሰ ጭነት፣ ደረሰኝ #402 |
| index.html + HomePage SEO description | … dermatological peptide serums, and artisanal fragrances | Skincare, makeup and fragrance from international brands, delivered in Ethiopia. | |
| AiGuidedQuiz budget option | Luxury Atelier (ETB 150+) | Premium (ETB 150+) | ከፍተኛ ዋጋ (ETB 150+) |

**Product-level follow-up (M):** add optional `CountryOfOrigin` (የተመረተበት አገር) and a free-text `BrandClaims` field (e.g. "Cruelty-free per brand") to `Product`, editable in the admin form and shown on the product page. Origin and certification claims then live with the product they're true for. Needs a schema change (see D1/Q2).

**Other wording (I7):** Add to Bag → Add to cart (ወደ ጋሪ ጨምር); Bag → Cart (ጋሪ); Quick Add → Add (ጨምር); Explore Haute Collection → Shop now (አሁን ይግዙ); Featured Formulations → Featured products (ተመራጭ ምርቶች); Explore by Discipline → Shop by category (በምድብ ይግዙ); Description & Formulation → Details (ዝርዝር መረጃ); Application Ritual → How to use (አጠቃቀም); Complete Your Ritual → Goes well with (አብረው የሚሄዱ). Order statuses everywhere: በመጠባበቅ ላይ / በዝግጅት ላይ / ተልኳል / ደርሷል / ተሰርዟል. All Amharic needs a native-speaker review before release.

---

## 3. Prioritised plan (Phase 3)

### P0 — bugs, security, data integrity
1. **A1 + B9 + A9** Atomic stock deduction/restoration (conditional `UPDATE … WHERE StockQuantity >= @qty` via `ExecuteUpdateAsync`, inside a transaction with the order insert). No schema change.
2. **B1** Order status state machine; block re-activating cancelled orders.
3. **B2** Enforce idempotency key: unique index on `ClientRequestId`, scope lookup to the same user, handle the unique-violation race by returning the existing order.
4. **B3** Atomic coupon usage increment (conditional update).
5. **A5 + A6** Reject inactive variants; require a variant when a product has variants.
6. **A2 + A3** Product edit must not overwrite stock or recreate variants (update variants in place by id; stock changes only via `/inventory/adjust`). ⚠️ API contract change — `StockQuantity` in `UpdateProductRequest` would be ignored for existing products.
7. **C1 + C2** JWT secret from env/user-secrets, fail fast in non-Development if missing; seed demo users only in Development.
8. **C3** Reject tokens for inactive users / changed roles (lightweight check in `OnTokenValidated`, cached).
9. **C4 + C5** Rate-limit reviews and coupon validation; require auth for reviews (⚠️ API behaviour change).
10. **A4** Stop cascading audit-trail deletes (Restrict / soft delete).
11. **C10 (NuGet part)** Bump EF Core / JWT packages to latest 8.0.x patch.
12. **I1** Empty checkout address and wallet fields (remove the pre-filled fake address).
13. **I2 + I3** Replace maker/origin/certification claims with reseller-accurate copy (EN + AM); stop promising a Telebirr PIN prompt until payments are real.

### P1 — performance, reliability
12. **D1** Adopt EF Core migrations with a baseline (needs your OK — see questions).
13. **D2 / D3 / A10** Indexes, explicit FK behaviours, `CHECK (StockQuantity >= 0)`.
14. **D5 / D6** Cap page sizes; paginate customers & my-orders.
15. **E1** Analytics aggregated in SQL / date-bounded.
16. **F5** Map `DbUpdateException` → 409.
17. **C8 / C11** Forwarded headers, HTTPS redirect, CSP.
18. **G2** ESLint + a CI workflow running build + tests.

### P2 — refactors & features
19. **F1 / B4** Extract shared order-line pricing / coupon service.
20. **C7** Request validation (DataAnnotations — already in the framework, no new dependency).
21. **B5 / B6** Payment status for COD, refund flow (needs your decisions).
22. **C10 (npm)** react-router 7 / zod 4 upgrades.
23. **H1–H6** Reorder points, CSV import/export, reports, moderation, a11y.
24. **I4–I8** Ethiopian address fields, translated staff screens, dev-only demo logins, plain wording, readability (Ethiopic font, `lang`, sizes, aria-labels).
25. **I2 follow-up** Per-product `CountryOfOrigin` and brand-claim fields.

### Proposed first batch (on branch `fix/inventory-integrity`)
0. Add test project `backend/tests/LuminaBeauty.Application.Tests` (xUnit + SQLite in-memory) and wire into the `.sln`.
1. **A1/B9** atomic stock — failing concurrency test first (two parallel orders for the last unit → exactly one succeeds, stock = 0).
2. **B1** status state machine — failing test: cancelled → processing must fail and stock stays consistent.
3. **B2** idempotency — failing test: same key twice → one order; different user's key → no leak.
4. **B3** coupon usage limit under concurrency.
5. **A5/A6** variant validation.
6. **C1/C2** secret + dev-only seed.

Each as a separate commit, with build + tests run after each.

---

## 4. Open questions (need your decision before/while implementing)

1. **Test framework:** OK to add xUnit (+ `Microsoft.EntityFrameworkCore.Sqlite` in-memory) as a new test project? It's the .NET default, but it is a new dependency.
2. **Migrations (D1):** Adopt EF Core migrations now (baseline migration that existing DBs get marked as applied), or keep the existing `DbInitializer` idempotent-DDL convention for the small index changes in batch 1 (B2 unique index)?
3. **Status transitions (B1):** Proposed allowed transitions: `Pending→Processing|Cancelled`, `Processing→Shipped|Cancelled`, `Shipped→Delivered`, `Delivered`/`Cancelled` terminal. Should admins be able to cancel a **Shipped** order (e.g. lost parcel)?
4. **Product edit (A2/A3):** OK that editing a product no longer changes stock (stock only via Inventory → Adjust, which is audited)? This changes how the admin product form behaves.
5. **Reviews (C4):** Require login to post reviews, or keep anonymous but rate-limited + held for moderation?
6. **Payments (B5):** Should `CashOnDelivery` orders start as `PaymentStatus.Pending`?
7. **JWT secret (C1):** The committed secret should be considered compromised. If this is deployed anywhere, rotate it; I'll move it to user-secrets / env var `JwtSettings__Secret`.

**Decisions taken (2026-12-09):** Q1 xUnit (default, batch 1) · Q2 kept the `DbInitializer` idempotent-DDL convention, no migrations yet (default) · Q3 Shipped orders cannot be cancelled (default) · Q4 **yes**, stock only via Inventory → Adjust (owner) · Q5 **require login** (owner) · Q6 **yes**, new online orders start payment Pending (owner) · Q7 secret moved to configuration (done; rotation is the owner's action).

---

## 5. Progress log

### Batch 1 — branch `fix/inventory-integrity` (2026-12-09)

Decisions taken with defaults (questions 1–7 above were not answered explicitly; batch approved):
- **Q1** xUnit added. **Q2** No EF migrations yet; the one schema change (B2 index) follows the existing `DbInitializer` idempotent-DDL convention. **Q3** Shipped orders **cannot** be cancelled (one-line change in `OrderStatusTransitions` if you want it). Q4–Q6 not touched in this batch.

| Commit | Item | What changed | Tests |
|---|---|---|---|
| `3d9652f` | G1 (start) | New `backend/tests/LuminaBeauty.Application.Tests` (xUnit, temp SQLite file per test) | 2 |
| `539d7d0` | **A1, A9, B9** | `StockOperations`: conditional `UPDATE … SET StockQuantity = StockQuantity + Δ WHERE StockQuantity + Δ >= 0`; used by orders, POS, admin adjust, cancel restock; each flow in a transaction; cancel claimed atomically | 7 (was: **12 parallel buyers for 5 units → 11 orders**) |
| `6db3a5d` | **B1** | `OrderStatusTransitions` (Domain); admin dialog disables invalid targets and shows API errors | 10 |
| `3c04cbe` | **B2** | Unique index `IX_Orders_ClientRequestId` (model + `DbInitializer` for existing DBs); replay only to same user / same staff member | 7 |
| `dc1393b` | **B3** | Coupon use consumed/released with conditional updates | 4 |
| `c424b71` | **A5, A6** | Reject inactive variants; require a variant for variant products; variant id `0` no longer 500s; UI hides inactive variants | 7 |
| `ac7ce74` | **C1, C2** | `JwtSecret.Resolve` (fail-fast outside Dev, rejects leaked key); secret removed from `appsettings.json`; demo seed Dev-only + admin bootstrap; `launchSettings.json`; README | 12 |

**Verification:** `dotnet build` ✅ 0 warnings · `dotnet test` ✅ **49/49** · `tsc --noEmit` ✅ · `vite build` ✅ · Lint: none configured.
Manual run against a scratch DB: Production without secret refuses to start ✅; Development run seeds, admin login + admin API ✅; HTTP end-to-end: missing variant → 400, order deducts 2, duplicate submit returns same order with no extra deduction, cancel restores stock, reactivating cancelled order → 400 ✅.

**API behaviour changes (contracts unchanged, new 400s):** `PUT /api/orders/{id}/status` rejects invalid transitions; `POST /api/orders` and `/api/orders/in-store` reject inactive/missing variants and reused request ids from a different caller.

### Status of P0 list (updated after batch 3)
1 ✅ · 2 ✅ · 3 ✅ · 4 ✅ · 5 ✅ · 6 ✅ · 7 ✅ · 8 ✅ · 9 ✅ · 10 ✅ · 11 ✅ · 12 ✅ · 13 ✅ — **all P0 items done.**

### New follow-ups found during batch 1
- ✅ *(batch 3)* Checkout/POS regenerated the idempotency key on any error; now only after a definite 4xx.
- SQLite serialises writers; under heavy parallel checkout requests queue on the write lock (the 12-buyer test takes several seconds). Fine at current scale; revisit if moving to a server DB (the conditional updates are already portable).
- A product whose variants are *all* inactive still shows on the storefront; add-to-cart then fails at checkout with a clear message. Consider hiding such products. — S
- ✅ *(batch 3)* `ProductService.UpdateProductAsync` no longer writes `StockQuantity` (A2).

### Batch 2 — branch `fix/ui-copy-reseller` (2026-12-09, based on `main` after PR #1 was merged)

| Item | What changed |
|---|---|
| **I1** | Checkout address and wallet fields start empty (city stays "Addis Ababa", country "Ethiopia"). **Also fixed:** the form had no input for `state`, so every order was saved with the hidden default "Bole Sub-City"; the third field is now a required "Sub-city / Woreda" input bound to `state`. Postal code removed from the form (sent empty). Wallet number is optional (it was never sent to the API). Ethiopian placeholders; contact and address labels now translated. |
| **I2** | Replaced maker/origin/certification copy in EN and AM: hero, routine section (generic steps), footer about + pillars, product-page badge, tracking steps, AI banner/results, cart-empty text, confirmation text, SEO title/description, `index.html` meta, admin "Atelier" labels, quiz budget label. Removed the home-page stats (98% / 16hr / 100% cruelty-free) and the "Award Winner 2026" label. "100% Authentic" removed (owner didn't confirm authorized-distributor sourcing). |
| **I3** | Gateway panels no longer promise a Telebirr PIN prompt or instant CBE verification; they say payment is not taken on the website. "Tracking will be emailed" (no email is sent) → track by order number. Confirmation page "Total Paid" → "Total Amount", "Track Live Delivery" → "Track Order". |

**Verification:** `tsc` ✅ · `vite build` ✅ · no frontend test runner exists (adding one would be a new framework; not done). Browser check against a scratch DB in EN and AM: home, footer, checkout, confirmation render the new copy; a test order placed through the form saved `state: "Kirkos, Woreda 08"`, empty postal code, no pre-filled values.

**Still open from I-section** (updated after batch 3)
- Demo **database content** still says "Lumina Atelier" (brand), "dermatologically formulated" (category description), "Bulgarian Damask roses" (a product), and the demo coupons describe discounts in `$`. It is seeded in Development only; production content is entered by admins. Update `DbInitializer` demo data if the demo should reflect a reseller.
- ✅ B5 payment status, I5, I6, I7, I8 — done in batch 3.
- COD panel text "same-day courier delivery across Addis Ababa (Bole, Kazanchis, …)", footer "Express Delivery", and the product page's "30-Day Luxury Guarantee" are operational promises I can't verify — confirm or adjust.

### Batch 3 — same branch `fix/ui-copy-reseller` (2026-12-09)

Owner decisions applied: Q4 stock via Adjust only, Q5 reviews need login, Q6 online orders start payment Pending.

| Commit | Item | What changed | Tests |
|---|---|---|---|
| `457e710` | **B5** | Online orders start `PaymentStatus.Pending` (in-store stays Paid); admin order list shows payment status and the dialog can set it | 5 |
| `afe5e27` | **A2, A3, A4** | Product edit never writes stock; variants updated in place (optional `CreateVariantRequest.Id`, else SKU match); removed variants with history deactivated; delete refused for products with order/stock history; admin form shows stock read-only | 9 |
| `3c0a7f9` | **C4, C5** | Reviews require sign-in (401 when anonymous) + "strict" rate limit; coupon validation rate-limited; product page opens sign-in instead of the review form | 2 |
| `cc18b02` | **C3** | `UserAccessValidator`: token rejected if user deleted, inactive or role changed (60 s cache) | 4 |
| `90ad35b` | **D5** | `Paging.Normalize`: pageSize 1..100, pageIndex ≥ 1 on all paged endpoints | 5 |
| `da511ba` | **D2** | Indexes on Orders (CreatedAt, Status, SalesChannel+CreatedAt, CustomerEmail), InventoryTransactions (ProductId+CreatedAt), Reviews (ProductId+IsApproved), StockVerifications (Status+SubmittedAt); model + `DbInitializer` | 2 |
| `a577987` | **F5** | Unique-constraint and concurrency errors → 409 with a "reload and retry" message | 3 |
| `d1368d2` | **C10 (NuGet)** | EF Core / SQLite / Relational / JwtBearer 8.0.8 → 8.0.34; `--vulnerable --include-transitive` reports none | — |
| `e347b9b` | batch-1 follow-up | Checkout/POS keep the idempotency key after timeouts, network errors, 5xx and 409 | — |
| `d02e0dd` | **I6** | Demo logins only in dev builds (or `VITE_SHOW_DEMO_LOGINS=true`); demo passwords no longer in the production bundle; `vite-env.d.ts` | — |
| `1ee8eef`, `a3158e8` | **I7** | Plain wording EN + AM (Cart/ጋሪ, Product, How to use, Shop by category …); newsletter text no longer promises things the form doesn't do | — |
| `5253014` | **I8** | Noto Sans Ethiopic, `<html lang>` follows language, 9–11px text → 12px in Amharic only, unnamed buttons/links named | — |
| `5353883`, `2782233` | **I5** | Sales screens, customer leftovers and the whole admin console translated (664 keys per language); translated order/payment/stock-event statuses | — |

**Verification:** `dotnet test` ✅ **79/79** · `dotnet build` ✅ 0 warnings · `tsc` ✅ · `vite build` ✅ · no vulnerable NuGet packages. Browser checks against scratch databases: Amharic mode on storefront, Sales and every admin page and dialog shows no English UI text (only data such as product and customer names); `lang`, font and text size checked; accessible-name scan of storefront pages (desktop + mobile) clean.
Correction to section I8: the earlier figure "~6 of 181 buttons have an aria-label" came from a crude text search; in the real pages most buttons were already named by visible text or `title`. The browser scan found the few that weren't.

**API behaviour changes in batch 3 (no breaking request/response shape changes):** anonymous `POST /api/reviews` → 401; `UpdateProductRequest.StockQuantity` ignored for existing products; `CreateVariantRequest.Id` added (optional); `DELETE /api/products/{id}` → 400 when the product has history; page sizes capped at 100; conflicts → 409.

### Remaining work (not started; each needs a decision or is a feature)
- **D1** EF Core migrations (schema still evolves through `DbInitializer`). — M, needs OK
- **D3 / A10** explicit FK behaviours and a `CHECK (StockQuantity >= 0)` — easiest after D1.
- **D6** paginate my-orders and the customer list; **E1** analytics computed in SQL / date-bounded. — S/M
- **C7** request validation (DataAnnotations); **C8 / C11** forwarded headers, HTTPS redirect, CSP. — S/M
- **B6** refunds / partial refunds; **A7** what a denied restock check should do to stock. — product decisions
- **G2** CI workflow (build + tests) and ESLint (new dev dependency). — S, needs OK for ESLint
- **C10 (npm)** react-router 7 / zod 4 major upgrades. — M, breaking
- **F1 / B4** shared order-line/coupon logic between online and POS orders. — M refactor
- **H1–H6** reorder points, CSV import/export, reports, review moderation. — features
- **I2 follow-up** per-product `CountryOfOrigin` / brand-claim fields. — M, schema change
- Newsletter form never stores the email (decide: build a subscriber list or remove the form). `SalesHistoryPage` is not routed anywhere (dead code). An Amharic speaker should review all Amharic text.
