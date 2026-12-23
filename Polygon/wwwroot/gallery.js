(() => {
    const root = document.documentElement;
    const preferred = window.matchMedia("(prefers-color-scheme: dark)");
    const themeKey = "polygon-theme";
    let savedTheme;
    try { savedTheme = localStorage.getItem(themeKey); } catch {}

    function applyTheme() {
        const mode = savedTheme === "light" || savedTheme === "dark"
            ? savedTheme : preferred.matches ? "dark" : "light";
        if (root.dataset.bsTheme !== mode) root.dataset.bsTheme = mode;
    }

    applyTheme();
    preferred.addEventListener("change", applyTheme);
    window.addEventListener("storage", event => {
        if (event.key === themeKey || event.key === null) {
            savedTheme = event.newValue;
            applyTheme();
        }
    });
    // Enhanced SSR navigation reconciles the html attributes before the next paint.
    new MutationObserver(applyTheme).observe(root, {attributeFilter: ["data-bs-theme"]});

    let lastY = 0;
    let distance = 0;
    function showNavigation() {
        distance = 0;
        lastY = Math.max(0, window.scrollY);
        root.removeAttribute("data-nav-hidden");
    }

    window.addEventListener("pageshow", showNavigation);
    document.addEventListener("focusin", event => {
        if (event.target.closest(".site-header")) showNavigation();
    });
    document.addEventListener("scroll", () => {
        const y = Math.max(0, Math.min(window.scrollY, root.scrollHeight - window.innerHeight));
        const delta = y - lastY;
        lastY = y;
        if (y < 82 || document.querySelector(".profile-menu[open], .site-header :focus-visible")) {
            showNavigation();
            return;
        }
        if (Math.sign(distance) !== Math.sign(delta)) distance = 0;
        distance += delta;
        if (distance > 26 && !root.hasAttribute("data-nav-hidden")) {
            root.setAttribute("data-nav-hidden", "");
        }
        if (distance < -5) showNavigation();
    }, { passive: true });

    // The list is rendered after its query completes, too late for native scroll restoration.
    const adminScroll = new Map();
    customElements.define("admin-list", class extends HTMLElement {
        connectedCallback() {
            const position = adminScroll.get(location.href);
            if (position == null) return;
            adminScroll.delete(location.href);
            requestAnimationFrame(() => { if (this.isConnected) window.scrollTo(0, position); });
        }
    });

    let previousGallery = null;
    document.addEventListener("click", event => {
        if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey || event.button !== 0) return;
        if (event.target.closest("admin-list article a, admin-list article button")) {
            adminScroll.clear();
            adminScroll.set(location.href, scrollY);
        }
        const card = event.target.closest(".work-link, .comments");
        if (card) previousGallery = { project: card.pathname, gallery: location.href, scroll: scrollY };
        if (event.target.closest("[data-gallery-back]") && previousGallery?.project === location.pathname) {
            event.preventDefault();
            Blazor.navigateTo(previousGallery.gallery);
            return;
        }
        if (event.target.closest(".theme-toggle")) {
            savedTheme = root.dataset.bsTheme === "dark" ? "light" : "dark";
            applyTheme();
            try { localStorage.setItem(themeKey, savedTheme); } catch {}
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

    // A project may finish loading after the router has already looked for the fragment.
    customElements.define("project-view", class extends HTMLElement {
        fitCover({ target }) {
            if (!target.matches(".hero-cover") || !target.naturalHeight) return;
            const ratio = target.naturalWidth / target.naturalHeight;
            target.classList.toggle("portrait-cover", ratio <= 1.1);
            this.style.setProperty("--cover-width", "min(" + (48 * ratio) + "svh," + (460 * ratio) + "px)");
        }

        disconnectedCallback() {
            this.removeEventListener("load", this.fitCover, true);
        }

        connectedCallback() {
            // Blazor can connect the custom element before inserting its image.
            this.addEventListener("load", this.fitCover, true);
            const cover = this.querySelector(".hero-cover");
            if (cover?.complete) this.fitCover({ target: cover });
            const fragment = location.hash.slice(1);
            if (!fragment) return;
            requestAnimationFrame(() => requestAnimationFrame(() => {
                if (!this.isConnected || location.hash.slice(1) !== fragment) return;
                const target = document.getElementById(fragment);
                if (target && this.contains(target)) target.scrollIntoView({ block: "start", behavior: "instant" });
            }));
        }
    });

    // Native modal focus and Escape, without blocking the Blazor circuit on prompt().
    customElements.define("admin-confirmation", class extends HTMLElement {
        connectedCallback() {
            queueMicrotask(() => {
                const dialog = this.querySelector("dialog");
                if (!dialog?.isConnected || dialog.open) return;
                dialog.addEventListener("cancel", event => {
                    event.preventDefault();
                    dialog.querySelector("[data-cancel]").click();
                });
                dialog.showModal();
            });
        }
    });
})();
