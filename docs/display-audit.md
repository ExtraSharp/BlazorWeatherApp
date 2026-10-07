# Dashboard display audit — 7 October 2026

> Update: the eight findings below have now been addressed. See [the repair evidence and validation](display-fixes.md). The score below describes the pre-repair interface, not the current implementation.

## Implementation integrity verdict: fail

The dashboard has useful weather content and functioning data views, but its layout system does not consistently support reading that content. The climate matrix keeps the same desktop structure at every width, the daily chart delegates its mobile layout and controls to library defaults, and climate-specific table styling leaks into another data view. These are verified implementation problems, not just a preference about appearance.

This audit supersedes the **15/20 · Good** UI assessment in `review.md`. That assessment checked containment and successful rendering but did not adequately check whether the data remained readable and comparable. No application code was changed during this audit.

## Health score

| Dimension | Score | Evidence |
|---|---:|---|
| Accessibility | 2/4 | Good labels, focus indicators and semantic tables; chart paging has incorrect control roles and an unnamed forward control. |
| Performance | 3/4 | No expensive custom motion; broad render-blocking theme CSS and a chained external font request remain. |
| Responsive design | 1/4 | Climate labels dominate mobile width; the daily plot narrows to 189px at 390px and 119px at 320px. |
| Theming | 2/4 | Shell tokens exist; chart typography and data colors are independently configured. |
| Implementation integrity | 2/4 | Library defaults, reused table selectors and mixed aggregation color scales produce inconsistent presentation. |
| **Total** | **10/20** | **Acceptable — significant work needed. Display readiness fails.** |

Eight issues: **0 P0, 3 P1, 5 P2, 0 P3**. The first pass should address the climate matrix, mobile plot and chart controls together. Spacing and typography should follow those structural changes.

## Evidence and scope

Inspected the running Release app at `http://localhost:5285/`, with Dresden-Hosterwitz observations and October comparison data. One batched inspection covered 1440×1000, 1024×900, 390×844 and 320×844 viewports. Measurements use CSS pixels; the browser's vertical scrollbar takes 15px from the available document width. Resized charts were allowed to settle before measurement.

| Requested viewport | Climate viewport | Climate table | Sticky label column | Daily plot width |
|---|---:|---:|---:|---:|
| 1440px | 1118px | 1118px | 202px | Fits the desktop card |
| 1024px | 927px | 1071px | 193px | Fits the tablet card |
| 390px | 317px | 1071px | 193px — 61% | 189px |
| 320px | 247px | 1071px | 193px — 78% | 119px |

Screenshots: [desktop](audit-desktop.png), [tablet](audit-tablet.png), [mobile](audit-mobile.png), [climate detail](audit-climate-mobile.png). The climate detail includes the visible keyboard focus outline.

Checks included DOM geometry, computed styles, visible SVG content, chart pagination, keyboard focus and horizontal table scrolling, CSS inspection, and local static asset sizes. This is not a full assistive-technology certification or a network/LCP benchmark. Actual text-only zoom, dark mode and every error state were not re-tested. Dark mode is not an established product requirement and is not counted as a defect.

## P1 — major

### 1. Climate matrix has no usable narrow layout

- **Location:** `Server/Components/Pages/HeatMap.razor:1`; `Server/wwwroot/css/styles.css:314`–`316`.
- **Category:** Responsive design.
- **Verified behavior:** All 13 data columns and nine measures retain non-wrapping labels and 24px of horizontal cell padding. At 1024px, December is partially clipped and Year is outside the visible area. At 390px, the 193px sticky label column leaves less than two complete months. At 320px, even January cannot fit completely beside the label column.
- **Impact:** Comparing seasons requires repeated horizontal panning. The annual summary is easy to overlook. The interface contains the table, but does not make it practical to read.
- **Standard:** Do not treat all table scrolling as a WCAG failure. Data tables have a two-dimensional-layout exception under [WCAG 1.4.10 Reflow](https://www.w3.org/WAI/WCAG22/Understanding/reflow.html). This finding concerns usability and the avoidable dominance of the label column.
- **Recommendation:** Make the complete matrix fit at the supported desktop width using deliberate column sizing and shorter, wrapping measure labels. Provide a mobile view with a month selector and vertically arranged measures, or a metric selector with readable monthly values. Retain the full semantic table as an alternate view. Keep Year visibly distinct. Add a visible overflow cue wherever scrolling remains.
- **Suggested command:** `$impeccable adapt`.
- **Acceptance:** At 1024px, all desktop columns are readable without hidden Year values. At 320px and 390px, one chosen month's complete measures can be read without horizontal panning, and users can reach every other month and Year.

### 2. Daily comparison chart spends too much mobile width on axes

- **Location:** `Server/Components/Pages/WeatherChart.razor:4`–`30`; `Server/Components/Pages/Index.razor:98`.
- **Category:** Responsive design.
- **Verified behavior:** Two vertical axis titles, two tick scales, a repeated internal title and four series share a 317px chart. Its actual plotting area is only 188.6px wide. At 320px, that area falls to 118.6px and the title becomes “Daily averages from complet...”. Every temperature series retains markers on all 31 days. The legend becomes two pages; the dark mean-temperature line is plotted while its key is absent from the first page.
- **Impact:** Points and bars become crowded, trends are harder to compare, and one plotted series is initially unexplained. Shrinking the SVG to the container does not produce a readable mobile chart.
- **Standard:** Readability/usability finding; no automatic WCAG failure is inferred from chart width.
- **Recommendation:** Use an explicit mobile chart configuration. Put units in a compact heading or legend, reduce marker density, use intentional day tick intervals, and keep all four series keys visible. If the dual scale still leaves too little plotting width, stack temperature and precipitation plots with a shared day axis. Remove the redundant internal title and set the chart height intentionally.
- **Suggested command:** `$impeccable adapt`.
- **Acceptance:** At 320px and 390px, every plotted series has a visible key, titles remain complete, and trends can be read without a compressed cluster of markers. Desktop retains meaningful daily detail.

### 3. Chart legend paging controls lack proper names and roles

- **Location:** Library output from `Server/Components/Pages/WeatherChart.razor:4`.
- **Category:** Accessibility / Responsive design.
- **Verified behavior:** SVG paging arrows are 8×8px paths with `role="img"`. The backward arrow has the generic name “Legend paging”; the forward arrow has an empty accessible name and no usable `tabindex` value. Pointer interaction changes the legend page. Series-toggle SVG groups are approximately 17px high.
- **Impact:** Assistive technology does not receive a clearly named forward/backward control. The small arrows are difficult to target on a phone, especially when paging is needed to identify the mean series.
- **Standard:** The interactive paging output needs correction against [WCAG 4.1.2 Name, Role, Value](https://www.w3.org/WAI/WCAG22/Understanding/name-role-value.html). The 44px target recommendation follows [WCAG 2.5.5 Target Size (Enhanced), Level AAA](https://www.w3.org/WAI/WCAG22/Understanding/target-size-enhanced.html); an AA target-size failure is not inferred from size alone because spacing exceptions must be considered.
- **Recommendation:** Prefer a visible, wrapping HTML legend with appropriately sized native buttons and state labels. If paging remains, provide separately named Previous/Next legend buttons, keyboard activation, and focus/state feedback. Do not assume the vendor's SVG defaults meet the intended interaction requirements.
- **Suggested command:** `$impeccable harden`.
- **Acceptance:** All series keys and actions are accessible by keyboard with clear names and state. Interactive targets are at least 44px high, and paging is unnecessary on the default mobile view.

## P2 — minor

### 4. Equal-height cards create a large empty current-weather panel

- **Location:** `Server/wwwroot/css/styles.css:161`; `Server/Components/Pages/Index.razor:66`.
- **Category:** Implementation integrity / Responsive design.
- **Verified behavior:** Default grid stretching makes both cards 531px tall at 1440px. The current-weather content finishes 234px above its card bottom, while the historical card uses its height. The climate section therefore starts roughly 947px down the page.
- **Impact:** Empty chrome consumes attention and pushes the principal data views further down. The two cards imply equal density despite very different content.
- **Recommendation:** Use content-sized card alignment, or redesign the top area into a compact current summary and a properly sized comparison panel. Preserve reading order on mobile; do not fill the blank space with invented content.
- **Suggested command:** `$impeccable layout`.
- **Acceptance:** Current conditions do not inherit more than 200px of avoidable blank space from the historical panel.

### 5. Heatmap mixes different aggregation scales without a visible explanation

- **Location:** `Server/Components/Pages/HeatMap.razor:6`, `23`, `28`–`39`.
- **Category:** Implementation integrity.
- **Verified behavior:** The reverse label loop places record low below rain and sunshine, separating it from the other temperature measures. No visible groups or color legend explain records, daily means and monthly extremes. Year uses the same precipitation/sunshine thresholds as month cells: sunshine above 300 hours and precipitation above 200mm clamp to the strongest color. Annual values of 1906.1 hours and 595.5mm therefore saturate.
- **Impact:** The table has 117 colored data cells, but its visual structure does not explain which quantities can meaningfully be compared. Annual totals appear on the monthly scale, and temperature extremes are split across the table.
- **Recommendation:** Group daily temperature averages, temperature extremes and monthly totals. Add a concise visible color key and distinguish Year structurally. Use an appropriate annual scale or neutral summary treatment for totals; preserve the actual numbers and sample-period explanation.
- **Suggested command:** `$impeccable clarify`, followed by `$impeccable layout`.
- **Acceptance:** Users can identify each measure group and the color meaning. Annual totals do not imply a like-for-like monthly comparison.

### 6. Charts and shell use separate typography and color definitions

- **Location:** `Server/wwwroot/css/styles.css:3`, `21`; `Server/Components/Pages/WeatherChart.razor:4`, `17`–`28`; `Server/Components/Pages/HeatMap.razor:34`.
- **Category:** Theming / Implementation integrity.
- **Verified behavior:** The shell computes to Montserrat. SVG title, axis and legend text compute to the library's Roboto font-family declaration. The chart has no explicit typography configuration. Series colors and heatmap palette endpoints are literals outside the shell token system.
- **Impact:** Text hierarchy changes at the boundary of the chart. Palette and type adjustments require independent updates, making inconsistent presentation more likely.
- **Recommendation:** Define chart typography and data-color roles in the incumbent design system, and apply them explicitly to library components and the table color scale. Preserve the existing visual identity unless a redesign is requested.
- **Suggested command:** `$impeccable typeset`.
- **Acceptance:** Chart titles, labels and legend use intentional typography consistent with the shell; data colors have named roles and a single source of truth.

### 7. Climate-table styling wrongly emphasizes daily precipitation

- **Location:** `Server/Components/Pages/WeatherChart.razor:38`; `Server/wwwroot/css/styles.css:318`.
- **Category:** Implementation integrity.
- **Verified behavior:** The daily-values table reuses `climate-table`. Its generic `:last-child` rule, intended to emphasize Year, makes daily precipitation bold while temperature columns remain regular. Computed weights in the first row are Day 700, Maximum 400, Mean 400, Minimum 400, Precipitation 700.
- **Impact:** Presentation implies a summary or special priority for precipitation that the data does not establish.
- **Recommendation:** Separate shared data-table primitives from climate-specific modifiers. Target an explicit annual-summary column class rather than the last column of every table.
- **Suggested command:** `$impeccable polish`.
- **Acceptance:** Only intended summaries receive emphasis; daily measurements follow consistent numeric styling.

### 8. Broad theme CSS and chained font loading add avoidable frontend cost

- **Location:** `Server/Components/App.razor:9`; `Server/wwwroot/css/styles.css:1`.
- **Category:** Performance.
- **Verified behavior:** The page loads the full Syncfusion Bootstrap theme. The Release static-asset manifest records 3,889,907 uncompressed bytes for `bootstrap5.css`, versus 251,525 for the chart script and 44,380 for the dropdown script. Montserrat is requested through a CSS `@import`, introducing another stylesheet dependency before font discovery.
- **Impact:** A broad theme adds transfer and CSS parsing cost for a page using a small subset of components. The font request chain can delay final typography. Compressed transfer size and real device timing were not benchmarked, so the uncompressed size must not be presented as network bytes.
- **Recommendation:** Profile the published page on a throttled mobile connection, then use supported component-scoped theme output if available. Load the retained font through an explicit head stylesheet or a suitable local font setup. Confirm that chart and dropdown styles remain intact.
- **Suggested command:** `$impeccable optimize`.
- **Acceptance:** Record actual compressed transfer and rendering timings; reduce demonstrably unused theme cost and avoid the nested font stylesheet request.

## Systemic patterns

- Responsive containment was treated as responsive usability. Both the matrix and SVG fit their wrappers while their actual information becomes difficult to use.
- Generic card stretching and inherited vendor defaults determine layout where the weather reading task needs explicit decisions.
- Presentation meaning is encoded by structural selectors such as `:last-child`, rather than named data roles.
- Data colors and chart typography are not integrated with the shell tokens.

## Positive findings

- Page headings, landmarks, input labels and error/status semantics are present.
- Tables have captions and row/column header scopes. The climate region is keyboard focusable, shows a 3px focus outline, and ArrowRight scrolls it.
- The daily chart has an alternate values table. Temperature lines differ by dash pattern as well as color.
- Main action buttons have 44px minimum height. The page itself does not horizontally overflow at the tested widths.
- Computed shell text contrast is sound: body text on white 14.54:1, muted text on white 6.29:1, primary button text 5.17:1. No shell-text contrast failure was verified.
- Weather icons have descriptions and explicit dimensions. Chart series animations are disabled; no custom layout-thrashing animation, broad `will-change`, or expensive blur was found in the inspected source.
- Sample periods, missing readings and observation sources are explained without representing the recent summary as a thirty-year climate normal.

The bundled detector ran once over the components and application stylesheet. It returned two warnings for the existing Montserrat declaration/import. Those are saturated-font taste warnings, not verified technical defects, and are not counted among the eight findings. A clean detector result would not establish a usable layout.

## Recommended sequence

1. **P1 — `$impeccable adapt`:** Rebuild the climate matrix's narrow presentation and give the daily chart an explicit mobile configuration.
2. **P1 — `$impeccable harden`:** Replace or correct the legend's interaction semantics and touch targets.
3. **P2 — `$impeccable layout`:** Remove the stretched blank panel and establish measure groups and annual-summary separation.
4. **P2 — `$impeccable clarify`:** Explain heatmap scales and aggregation relationships.
5. **P2 — `$impeccable typeset`:** Integrate chart typography and data-color roles with the existing shell.
6. **P2 — `$impeccable optimize`:** Measure the published asset cost and reduce the broad theme/font request chain where supported.
7. **P2 — `$impeccable polish`:** Correct table-specific emphasis and finish alignment and spacing after the structural repairs.

These commands can be run individually, together, or in a chosen order. Re-run `$impeccable audit` after fixes, using the same widths and the acceptance criteria above.
