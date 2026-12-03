(function () {
    // 1. Toggleable Christmas theme (enabled by default, persisted in localStorage)
    const themeKey = "pos-christmas-theme";
    const themeBtn = document.getElementById("pos-theme-toggle");
    const themeLabel = themeBtn?.querySelector(".pos-theme-toggle-label");

    function applyChristmasTheme(enabled) {
        document.body.classList.toggle("pos-theme-christmas", enabled);
        if (themeBtn) {
            themeBtn.setAttribute("aria-pressed", String(enabled));
        }
        if (themeLabel) {
            themeLabel.textContent = enabled ? "Giáng sinh" : "Giao diện chuẩn";
        }
    }

    const savedTheme = localStorage.getItem(themeKey);
    applyChristmasTheme(savedTheme !== "off");

    themeBtn?.addEventListener("click", () => {
        const nextEnabled = !document.body.classList.contains("pos-theme-christmas");
        localStorage.setItem(themeKey, nextEnabled ? "on" : "off");
        applyChristmasTheme(nextEnabled);
    });

    // 2. KiotViet-style 2-tier topbar dropdowns + responsive mobile menu
    const menubar = document.getElementById("pos-menubar");
    const mobileToggle = document.getElementById("pos-mobile-toggle");
    const dropdownItems = Array.from(document.querySelectorAll(".pos-menu-item.has-dropdown"));
    const mobileQuery = window.matchMedia("(max-width: 1080px)");

    function closeAllDropdowns(exceptItem) {
        dropdownItems.forEach((item) => {
            if (item === exceptItem) return;
            item.classList.remove("is-open");
            const btn = item.querySelector(".pos-menu-link");
            if (btn) btn.setAttribute("aria-expanded", "false");
        });
    }

    function setMobileOpen(open) {
        if (!menubar || !mobileToggle) return;
        menubar.classList.toggle("is-mobile-open", open);
        mobileToggle.setAttribute("aria-expanded", String(open));
        if (!open) closeAllDropdowns(null);
    }

    mobileToggle?.addEventListener("click", (e) => {
        e.stopPropagation();
        const next = !menubar?.classList.contains("is-mobile-open");
        setMobileOpen(next);
    });

    dropdownItems.forEach((item) => {
        if (item.classList.contains("is-disabled")) return;
        const trigger = item.querySelector(".pos-menu-link");
        if (!trigger) return;

        trigger.addEventListener("click", (e) => {
            e.preventDefault();
            e.stopPropagation();
            const willOpen = !item.classList.contains("is-open");
            closeAllDropdowns(willOpen ? item : null);
            item.classList.toggle("is-open", willOpen);
            trigger.setAttribute("aria-expanded", String(willOpen));
        });

        item.addEventListener("mouseenter", () => {
            if (mobileQuery.matches) return;
            closeAllDropdowns(item);
            item.classList.add("is-open");
            trigger.setAttribute("aria-expanded", "true");
        });

        item.addEventListener("mouseleave", () => {
            if (mobileQuery.matches) return;
            item.classList.remove("is-open");
            trigger.setAttribute("aria-expanded", "false");
        });
    });

    document.addEventListener("click", (e) => {
        if (menubar && !menubar.contains(e.target) && (!mobileToggle || !mobileToggle.contains(e.target))) {
            closeAllDropdowns(null);
            if (mobileQuery.matches) setMobileOpen(false);
        }
    });

    document.addEventListener("keydown", (e) => {
        if (e.key === "Escape") {
            closeAllDropdowns(null);
            setMobileOpen(false);
        }
    });

    mobileQuery.addEventListener("change", () => {
        closeAllDropdowns(null);
        setMobileOpen(false);
    });
})();
