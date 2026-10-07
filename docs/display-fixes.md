# Display repairs — 7 October 2026

Implemented the eight findings from [the display audit](display-audit.md), using Impeccable's adaptation, hardening, layout, clarification, typography, optimization and polish guidance. The existing Montserrat family, light surfaces and weather data remain the basis of the interface.

## Changes and evidence

| Audit finding | Repair | Verification |
|---|---|---|
| P1: climate matrix unusable on narrow screens | A labeled month selector presents all nine measures vertically. Every month and the annual summary remain available. An explicit comparison button opens the full semantic table. Desktop columns have deliberate widths. | At 1024px the table and container are both 927px wide, including Year. At 320px the default month view fits its 247px content area without page overflow. Annual selection shows 1906.1 hours and 595.5mm under **Annual totals** for the reviewed Dresden sample. |
| P1: mobile daily chart too cramped | Separate temperature and precipitation plots with units in HTML headings, matching day ticks, no duplicate SVG title and no per-day line markers. Plots stack on phones and sit beside each other on larger screens. | At 320px the temperature plot is 201.74px wide, up from 118.6px; the precipitation plot is 208.58px. At 390px they are 271.74px and 278.58px. All daily values remain available in the alternate table. |
| P1: inaccessible legend paging | Removed the paginated SVG legend. Four wrapping native buttons use explicit accessible names, `aria-pressed` state and controlled-plot associations. Their swatches retain distinct line patterns. | All four keys remain visible at 320px and 390px and have 44px minimum height. Keyboard activation changes the button state. The regression test confirms the corresponding chart series changes visibility. |
| P2: stretched empty current panel | Content-sized cards and compact, two-column historical measures replace equal-height stretching and repeated boxed rows. | At 1440px the current card is 347px high, with 25px bottom padding rather than 234px of empty space. The historical card is 413px high. |
| P2: unclear heatmap scales and aggregation | Grouped daily averages, temperature extremes and totals; added visible color keys and an expandable explanation. Year has a neutral, explicit summary treatment. | All nine measures and thirteen period columns remain present, with row/column headers and group headings. Annual totals do not use monthly color thresholds. Missing data and zero remain distinct. |
| P2: chart typography and color drift | Chart labels and tooltips use the incumbent family. Named CSS roles control the series and heatmap colors. | SVG strokes resolve to the intended red, dark and blue palette. Body, chart labels and picker use Montserrat. |
| P2: precipitation incorrectly emphasized | Split shared data-table styles from climate-specific annual-summary emphasis. | Daily precipitation uses ordinary numeric styling; the alternate values table contains no annual-summary class. Missing precipitation still renders as n/a. |
| P2: excessive theme and chained font request | Compile only the vendor's base, input, popup, spinner and dropdown dependencies. Remove the full theme package/reference. Load the retained font from the document head with preconnects. | Theme CSS falls from 3,889,907 to 658,469 uncompressed bytes (**83% smaller**), and from 498,773 to 154,794 gzip bytes (**69% smaller**). Generated CSS is committed; ordinary .NET builds do not require npm. |

## Validation

- Release solution build: **zero warnings and errors**.
- **46 tests passed**, including month selection, zero/missing/annual readings, comparison disclosure, and native legend state connected to actual series visibility.
- Release publish succeeded to `artifacts/display-publish`.
- Browser inspection covered 1440px, 1024px, 390px and 320px. It verified desktop Year visibility, phone reading order, all four legend targets, annual labels, comparison disclosure, keyboard interaction, station filtering and the corrected hidden loading spinner.
- At 320px, document width is 305px after the browser scrollbar: there is no horizontal page overflow. The optional complete comparison table intentionally scrolls within its own focusable region.
- The Blazor error panel remains hidden. The default Dresden coordinates and collapsed disclosures were restored after interaction checks.
- The single mechanical detector pass returned no findings. The preserved font is an incumbent identity choice, not evidence of layout quality.
- npm audit reports no vulnerabilities. Repository whitespace checks pass.

Screenshots: [desktop climate view](display-fixed-desktop.png), [phone month view](display-fixed-mobile.png), [charts](display-fixed-charts.png). The live local preview remains at `http://localhost:5285/`.

This verification uses the local Chromium-based browser and its viewport overrides. Actual phone hardware, other browser engines and a full assistive-technology conformance assessment were not part of this pass. Asset measurements establish the stylesheet reduction; they do not claim a measured LCP or INP improvement.

## Maintaining the smaller component theme

`styles/syncfusion.scss` imports the supported version-33 dependencies shared by ComboBox and DropDownList, including spinner visibility states. `package.json` and `package-lock.json` pin the theme to the same 33.1.44 version as the Blazor packages. Regenerate with `npm ci --ignore-scripts` and `npm run build:styles` after changing that source or upgrading the vendor packages. Commit the generated `Server/wwwroot/css/syncfusion.css` with the source change.
