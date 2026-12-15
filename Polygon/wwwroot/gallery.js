(() => {
    const root = document.documentElement;
    const preferred = window.matchMedia("(prefers-color-scheme: dark)");
    let theme;
    try { theme = localStorage.getItem("polygon-theme"); } catch {}
    root.dataset.bsTheme = theme || (preferred.matches ? "dark" : "light");

    let previousGallery = null;
    document.addEventListener("click", event => {
        if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey || event.button !== 0) return;
        const card = event.target.closest(".work-link, .comments");
        if (card) previousGallery = { project: card.pathname, gallery: location.href, scroll: scrollY };
        if (event.target.closest("[data-gallery-back]") && previousGallery?.project === location.pathname) {
            event.preventDefault();
            Blazor.navigateTo(previousGallery.gallery);
            return;
        }
        if (event.target.closest(".theme-toggle")) {
            const next = root.dataset.bsTheme === "light" ? "dark" : "light";
            root.dataset.bsTheme = next;
            try { localStorage.setItem("polygon-theme", next); } catch {}
        }
        const menu = document.querySelector(".profile-menu[open]");
        if (menu && !event.target.closest(".profile-menu summary")) menu.open = false;
    });

    document.addEventListener("keydown", event => {
        if (event.key === "Escape") document.querySelector(".profile-menu[open]")?.removeAttribute("open");
    });

    // Keep source and keyboard order row-first while allowing unequal card heights.
    class ProjectTiles extends HTMLElement {
        connectedCallback() {
            const resize = new ResizeObserver(entries => {
                for (const entry of entries) {
                    const height = entry.borderBoxSize[0].blockSize;
                    entry.target.style.gridRowEnd = "span " + Math.ceil(height + 18);
                }
            });
            this.resize = resize;
            const observe = () => {
                resize.disconnect();
                for (const child of this.children) resize.observe(child);
            };
            this.changes = new MutationObserver(observe);
            this.changes.observe(this, { childList: true });
            observe();
            if (previousGallery?.gallery === location.href) {
                const position = previousGallery.scroll;
                previousGallery = null;
                requestAnimationFrame(() => requestAnimationFrame(() => window.scrollTo(0, position)));
            }
        }
        disconnectedCallback() {
            this.resize.disconnect();
            this.changes.disconnect();
        }
    }
    customElements.define("project-tiles", ProjectTiles);
})();
