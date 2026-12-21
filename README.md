# Flare Fireplace Quotes v1.75.2

Windows WPF application for turning fireplace quote requests into priced PDFs, reviewed specification links, and Gmail drafts.

## Release highlights

v1.75.2 repairs Large fireplace links in Review links, emails and PDFs. RC120R keeps its quote code and opens the published RC120 documents. All four Large styles include CAD drawings and the Large installation manual. Additional files appear where published for that configuration. Reopen and regenerate older quotes to use the corrected links.

v1.75.1 opens new quotes in **Manual**. Enter the project and customer above the fireplace selector. Switch to **Auto** to paste a request above the same fields. A successful import opens Manual for review. Use **Compare** to keep the request beside or above the selector. Switching views keeps the request, quote and Undo intact.

v1.75.0 adds request checks, one-step Undo, local configuration favorites and visible save status.

- Paste a model and quantity, or put each model and its options under a distinct room name. Review any conflict before applying the request. An explicit Auto-fill updates supplied details and retains omitted values and compatible selections.
- A blue dot identifies an imported value. Green marks the next field. Click the readiness message or press F6 to move there. Use Ctrl+R for the request, Ctrl+M for the model, Ctrl+Enter in the request to apply it and Ctrl+Shift+P to preview.
- Use Undo after clearing a quote, removing a fireplace, recalling a quote or applying a request. Ctrl+Z outside text fields does the same. The recovery point lasts until another edit or a completed draft and stays in this window.
- Favorites reuse dimensions and selections. They exclude quantities, discounts, prices and customer details. Add or clear the current fireplace before applying a favorite.
- Review the prompts in Preview and Review links. Select an item to return to that field. Advisories do not prevent PDF creation. A valid single customer email is still required for a Gmail draft.

v1.74.1 puts a compact request bar above a wider selector. Use Paste request or Ctrl+V in the box to fill a blank quote. Switch to Side by side to keep the request open while choosing options. Recent quotes and Clear quote stay in the toolbar. The style picker, current fireplace summary and Review links show clear glass.

v1.74.0 opens the style cards on new quotes. Choose a family and style, then select a width and glass height. The selector shows the catalog SKU and base MSRP for one unit. Generate preview calculates the quote with quantities, options, media and discounts.

Paste a request into the empty request box on a blank quote to fill recognized details automatically. Use Auto to review the source. If work is already in progress, use Auto-fill or press Ctrl+Enter in the request box to apply the text deliberately. Typing a model code still works.

v1.73.0 expands the visual picker to six fireplace families, groups features and media, shows the active fireplace on the quote, and simplifies link review. A successful Auto-fill can hide the original request and Show request restores it. Workbook parsing reuses column information and formatted values. Old preview cleanup runs after the window loads.

v1.72.0 adds Four-Sided to the indoor style picker. It supports all 15 regular, high and extra-high models in the 2027 indoor catalog, including typed codes and Auto-fill. Matching base, glass and Summit prices are required for selected items. Four-Sided review cards list the corresponding dimensions, CAD, SketchUp and framing files. Other models retain their own links. Premium media follows the existing indoor quantities by width.

v1.71.1 uses the 2027 MSRP catalog immediately and offers the published Large lighting, panel and summer kit options in the feature selector. Review shows the active price book and any missing selections that block preview. Expand the comparison above a recalled quote’s PDF to see its original and current prices.

v1.70.3 corrects the quote PDF disclaimer for outdoor vent-free fireplaces: MSRP remains valid for 30 days and excludes installation costs. Outdoor and outdoor see-through pages no longer mention venting. Each page uses its own fireplace type, including quotes containing both indoor and outdoor models. Email copy is unchanged.

v1.70.2 completes Traditional Bonfire quoting for TRA-BON-42 and TRA-BON-46. Enter either part name or ordering SKU (TRABON42/TRABON46) in Model or use Auto-fill; the app infers the size and preserves the Bonfire burner identity. Both models retain their corresponding Traditional feature choices and offer premium media sized to a 45-inch fireplace, plus the matching complete oak log set. Premium choices include Gold, Aqua, and Chestnut glass, stones, stone balls, Driftwood, and Birchwood. The model-specific Bonfire product sheet accompanies the shared Traditional engineering documents.

The 1.70 improvements remain: an integrated text-message template manager, encrypted unfinished-quote autosave, fireplace duplication, individual photo removal, and editable specification URLs with duplicate-name validation. Live totals and their background pricing work have been removed. Smaller product-image assets, contextual help bubbles, native rounded Windows frames, and restrained Acrylic backgrounds streamline the interface. Indoor email drafts use the requested opening and exact HubSpot project consultation link.

The Text message button uses the current quote's customer details. Immediately after creating a Gmail draft it uses that completed quote for follow-up. Templates support `{FirstName}`, `{Project}`, `{Model}`, `{Consultation}`, and `{SalesName}`. Preview edits affect only the current message; New, Edit, Delete, and Undo manage reusable templates. Copy the message and number, open Phone Link, and paste, review, and send there. Phone Link does not provide a documented recipient-and-body prefill API, so this workflow uses Microsoft's documented launch URI and requires the final Send action in Phone Link.

Unfinished quotes restore into Review after restart. Customer fields, saved fireplaces, unfinished fireplace edits, photo references, and URL-review changes are recovered; PDFs and pricing are regenerated from current data. Clear and successful Gmail draft creation discard the unfinished autosave. Photo removal detaches a file from the quote without deleting the original. Specification URL changes affect the email link list; regenerate the PDF to refresh its separately generated contents.

Windows 11 supplies rounded native window corners and a subtle Acrylic backdrop. Cards and fields remain opaque for legibility; older Windows versions and high-contrast mode use an opaque fallback. Product card PNGs retain their transparent backgrounds and now total approximately 3.4 MB instead of 27.5 MB.

The updater is pinned to the Flare-managed GitHub release lane. Every update manifest must carry a valid RS256 signature from the public key embedded in the application. Every installer download must also match the release version, exact asset path, declared byte size, and SHA-256 hash before launch.

## Build and validate

Requirements: Windows, .NET 10 SDK, and Inno Setup 6 for installer builds.

```powershell
dotnet restore .\FlareQuotes.sln
dotnet format .\FlareQuotes.sln --verify-no-changes --no-restore --verbosity minimal
dotnet build .\FlareQuotes.App\FlareQuotes.App.csproj -c Release -p:TreatWarningsAsErrors=true
dotnet build .\FlareQuotes.Tests\FlareQuotes.Tests.csproj -c Release -p:TreatWarningsAsErrors=true
dotnet test --project .\FlareQuotes.Tests\FlareQuotes.Tests.csproj -c Release --minimum-expected-tests 400
.\scripts\Test-Coverage.ps1
dotnet list .\FlareQuotes.App\FlareQuotes.App.csproj package --vulnerable --include-transitive --format json --no-restore
dotnet list .\FlareQuotes.Tests\FlareQuotes.Tests.csproj package --vulnerable --include-transitive --format json --no-restore
```

The Gmail end-to-end test is reported as skipped because it creates and deletes real drafts. Run it only during a
credentialed manual verification. The coverage script runs the complete offline suite under Coverlet and enforces the
checked-in 45% aggregate line-coverage floor across production assemblies.

## Create the release deliverables

Run these commands from the repository root after the validation commands pass:

```powershell
$releaseVersion = "1.75.2"
$publishDir = Join-Path (Get-Location) "FlareQuotes.App\bin\Release\net10.0-windows\win-x64\publish"
$iscc = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"

dotnet restore .\FlareQuotes.App\FlareQuotes.App.csproj -r win-x64 --locked-mode -p:PublishReadyToRun=true
dotnet publish .\FlareQuotes.App\FlareQuotes.App.csproj -c Release -r win-x64 --self-contained true --no-restore -p:SelfContained=true -p:PublishSingleFile=false -p:PublishReadyToRun=true
& $iscc "/DMyAppVersion=$releaseVersion" "/DSourceDir=$publishDir" "/FFlare.Fireplace.Quotes" .\FlareQuotes.App\Installer\FlareFireplacesQuotesInstaller.iss
Compress-Archive -Path "$publishDir\*" -DestinationPath .\installer\Flare.Fireplace.Quotes-portable.zip -CompressionLevel Optimal -Force
```

If Inno Setup is installed elsewhere, replace `$iscc` with the full path to `ISCC.exe`. The Inno command writes `installer\Flare.Fireplace.Quotes.exe`.

## Publishing

Deliver updates through the app's startup update prompt. Publish the versioned GitHub release and signed update feed, then verify that the previous installed version detects the update. Do not provide standalone installer downloads as the normal update handoff.

Publish only from a clean, passing commit tagged `v1.75.2`, matching `Directory.Build.props`. The tag-driven GitHub
workflow performs formatting, tests, rendered Windows UI checks, packaging, manifest signing, and installer hash
verification before publishing. CodeQL continues independently on source changes. The updater metadata points to
that exact versioned installer and records its exact size and SHA-256.

Current user-facing release deliverables:

- `Flare.Fireplace.Quotes.exe`
- `Flare.Fireplace.Quotes-portable.zip`
- `flare-quotes-v2-latest.json` (signed update feed)
- `flare-quotes-v1-latest.json` (legacy v1.6.8 compatibility feed)
- `Flare.Fireplace.Quotes.spdx.json`
- `THIRD-PARTY-NOTICES.md`

The update manifests are metadata, not application packages. The tag-driven workflow generates them from the
verified installer, signs the v2 feed, and validates all draft assets before publication.

## Runtime data

User data is kept outside the installation under `%LOCALAPPDATA%\Flare Fireplace Quotes`. Quote history, unfinished quote autosaves, message templates, and Gmail OAuth tokens use Windows DPAPI with CurrentUser scope. Personalized text-message previews are temporary and are not saved to the template library. Credentials, tokens, user settings, logs, generated PDFs, and build output must never be committed or placed in source-only archives.
