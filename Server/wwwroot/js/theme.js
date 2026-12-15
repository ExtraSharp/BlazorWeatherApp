(() => {
    const key = "weather.theme";
    const system = window.matchMedia("(prefers-color-scheme: dark)");
    let preference = "system";
    try {
        const saved = localStorage.getItem(key);
        if (saved === "light" || saved === "dark") preference = saved;
    } catch { /* Storage is optional in private browsing. */ }

    function applyTheme() {
        const dark = preference === "dark" || (preference === "system" && system.matches);
        document.documentElement.dataset.theme = dark ? "dark" : "light";
    }

    // Apply before styles load, including on pages without the picker.
    applyTheme();
    system.addEventListener("change", applyTheme);

    customElements.define("weather-theme", class extends HTMLElement {
        connectedCallback() {
            // Both the HTML parser and Blazor can attach the group before its inputs.
            requestAnimationFrame(() => {
                const selected = this.querySelector(`input[value="${preference}"]`);
                if (selected) selected.checked = true;
            });
            this.onchange = event => {
                preference = event.target.value;
                applyTheme();
                try {
                    if (preference === "system") localStorage.removeItem(key);
                    else localStorage.setItem(key, preference);
                } catch { /* Keep the choice for this page even if storage is blocked. */ }
            };
        }
    });
})();
