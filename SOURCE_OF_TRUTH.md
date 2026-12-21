# Flare Fireplace Quotes Source of Truth

Version: **1.75.2** (Fireplace document links)

Repository: `kbAppDev/flare-fireplace-quotes-updates`

Updates are delivered through the app's startup update prompt. Release completion requires publishing the signed feed and verifying update detection from the previous installed version. Standalone installer downloads are not the normal user handoff.

Pinned update manifest:

```text
https://github.com/kbAppDev/flare-fireplace-quotes-updates/releases/latest/download/flare-quotes-v2-latest.json
```

Current user-facing release deliverables:

```text
Flare.Fireplace.Quotes.exe
Flare.Fireplace.Quotes-portable.zip
flare-quotes-v2-latest.json
flare-quotes-v1-latest.json (legacy updater compatibility only)
Flare.Fireplace.Quotes.spdx.json
THIRD-PARTY-NOTICES.md
```

The pinned `flare-quotes-v2-latest.json` file is mandatory-signed updater metadata. The automated workflow creates it
from the final installer's exact version, release URL, byte size, and SHA-256, verifies the signature and assets in
a draft release, and only then publishes. The v1 file remains solely to bootstrap existing v1.6.8 installations.

v1.75.2 uses the Large [Front Facing](https://flarefireplaces.com/flare-large-front/), [Left Corner](https://flarefireplaces.com/large-flare-left-corner-modern-fireplace/), [Right Corner](https://flarefireplaces.com/large-flare-right-corner-modern-fireplace/) and [Double Corner](https://flarefireplaces.com/large-flare-double-corner-modern-fireplace/) product pages for all 96 combinations. Regular glass keeps R on the quote and in the Front Facing SketchUp filename only. The published two-vent framing guides and Front Facing SketchUp files apply to 120, 140, 160 and 200 widths. Other vent counts have no matching published framing guides. Preserve reviewed custom links and deletions on recall. A general Download Center link appears once when a workbook file is missing.

v1.75.1 gives the builder Manual and Auto tabs with shared project and customer fields. Manual puts project details above the fireplace selector. Auto places the request first. Compare provides side-by-side and stacked layouts. Ctrl+V on a blank quote outside an editable field opens the same paste handler. Existing quote details still require explicit Auto-fill. Recovered request text stays editable until the user chooses to apply it.

v1.75.0 routes automatic and explicit imports through QuoteRequestAnalyzer. Automatic import requires an empty quote. Distinct, named, complete rooms can be imported as a group. Conflicts and incomplete groups need review. Explicit single-fireplace imports merge supplied information into the editor. Preview and link review include advisory checks with direct navigation. Existing pricing, draft restrictions and supported manual workflows remain in place.

One-step Undo holds the previous edit state in memory only. Per-user favorites store catalog choices, never prices or customer details. Autosave reports success and failure in the builder. The embedded PDF control is released after two minutes outside Preview. Outdoor link lookup reuses a workbook within one quote only.

v1.74.1 uses a single row of seven Indoor cards in compact view. Side by side keeps the request open to the left and wraps the cards. Paste request and Ctrl+V use the same guarded import. Apply an edited request deliberately using Auto-fill or Ctrl+Enter. Recent quotes and Clear quote remain available with the request hidden.

The app displays transparent glass on the Left Corner, Right Corner, Double Corner, Four-Sided, See Through and Room Definer cards in the style picker, the current fireplace summary and Review links. Solid firebox panels stay visible. Model selection, request parsing and pricing are unchanged.

v1.74.0 shows the style picker on blank quotes and keeps the request box visible. A paste into a fresh quote and the explicit Auto-fill command share one import path. Existing work requires explicit Auto-fill. The selection summary looks up the base SKU and unit MSRP from the active workbook without fetching resource links. Preview still calculates final pricing. Price tables and updater policy are unchanged.

v1.73.0 adds the family and dimension picker alongside typed model entry. The first unsaved fireplace is already part of a single-fireplace preview. Additional fireplaces remain pending until added. The price loader reads each formatted cell once and retains the workbook snapshot and cache checks. The 2027 price tables and signed updater policy are unchanged.

v1.72.0 uses the active indoor workbook for the exact Four-Sided DVFS, DGFS and SUM SKUs. The 2027 customer MSRP reference is the January Indoor book, pages 27–29. RGB LEDs are included. The standard indoor width rules apply to media because the book has no separate Four-Sided media table. Four-Sided links are limited to CAD, SketchUp, dimensions and wood and metal framing guides. Only the matched dimensions sheet is linked on the PDF. FS100H uses a lowercase .pdf extension. No generic product or feature links are assigned. The desktop app checks the two public framing PDF headers when preparing link review, without transmitting customer details. It leaves out unavailable PDFs without blocking pricing or other links.

v1.71.1 uses the 2027 MSRP catalog as soon as the update is installed. Large fireplaces offer optional RGB LEDs and Summer Kit. Front Facing, Left Corner and Right Corner Large models also offer reflective side panels. A configured custom workbook takes precedence. Review and the generated PDF identify the price book used. Quotes completed in this version keep an encrypted pricing snapshot for comparison on recall.

v1.70.8 completes Traditional 42/46 Summit and Bonfire feature availability, exact Light Stone pricing, Free Flow louver sizing, and imported interior detection. Pricing remains based on the supplied 2026 foundation. See docs/TRADITIONAL_OPTIONS_AUDIT_1.70.8.md for the verified option matrix and remaining unpriced digital timer.

v1.70.7 adds per-fireplace percentage discounts and quote-level custom terms. MSRP remains intact; discounts apply only to the underlying fireplace price, excluding included outdoor kits, optional features, and chargeable media. Amounts round once to cents on each extended fireplace line. The PDF keeps MSRP visible, shows the discount percentage and base MSRP after discount in red without a dollar-savings amount, and ends with custom terms in red. See docs/FIREPLACE_DISCOUNTS.md for calculation and persistence rules.

v1.70.6 refreshes all four price tables from the supplied October 20, 2026 foundation while preserving the four media calculation sheets. It retains Kyle's confirmed $335 DuraFlex and $888 LC60H prices, and the distinct EH side-screen SKU where the supplied file contains conflicting data. The full comparison, source hash, and scope are recorded in docs/PRICING_AUDIT_1.70.6.md.

v1.70.3 is based on the published v1.70.2 source and corrects only the outdoor quote PDF disclaimer. Outdoor and outdoor see-through pages exclude installation costs without mentioning venting; indoor and indoor-outdoor pages retain their existing wording. Mixed quotes choose the disclaimer independently for each fireplace page. Email copy is unchanged.

v1.70.2 extends the published v1.70.1 release with complete TRA-BON-42/46 identity, exact base pricing, shared Traditional features, 45-inch premium media quantities, and Bonfire-specific product sheets. Its base and media prices were checked against the supplied August 2026 indoor MSRP PDF. It retains the approved Phone Link templates, encrypted unfinished-quote autosave, removal of live totals, smaller card images, photo removal, fireplace duplication, editable/deletable URLs with duplicate-label checks, rounded Windows frames, contextual help, and subtle Acrylic backgrounds. The requested indoor email opening and consultation link are included. Deleted links remain absent from drafts, empty cards support manual re-addition, and review changes survive navigation. Phone Link is launched through Microsoft's documented URI; final paste, review, and Send remain in Phone Link. No paid publisher signing has been added. The existing 1.6.9 safeguards cover pricing correctness, workbook/PDF processing, privacy,
Gmail recovery, release validation, and automatic update authenticity. It also adds a built-in system check,
keyboard fireplace reordering, unique quote numbers, and accessibility labels without changing quote data.

Publication remains fail-closed until the exact tagged commit passes direct source-format verification, rendered
Windows snapshots, warnings-as-errors builds, automated tests, dependency-vulnerability audit,
installer-integrity checks, and release-asset verification. CodeQL continues independently on source changes so
the publishing job does not need a security-events write token.
