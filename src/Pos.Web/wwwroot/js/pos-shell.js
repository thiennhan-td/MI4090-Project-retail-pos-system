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

    // 2. Auto-hide hover sidebar on desktop + accessible click drawer on all viewports
    const toggleBtn = document.getElementById("pos-menu-toggle");
    const closeBtn = document.getElementById("pos-sidebar-close");
    const backdrop = document.getElementById("pos-backdrop");
    const sidebar = document.getElementById("pos-sidebar");
    const hoverZone = document.getElementById("pos-sidebar-hover-zone");
    const content = document.querySelector(".pos-main");
    const mobile = window.matchMedia("(max-width: 1024px)");

    if (!toggleBtn || !closeBtn || !backdrop || !sidebar || !content) return;

    let open = false;
    let hoverOpen = false;
    let hideTimer = null;

    function clearHideTimer() {
        if (hideTimer !== null) {
            window.clearTimeout(hideTimer);
            hideTimer = null;
        }
    }

    function setHoverOpen(nextHover) {
        if (mobile.matches) {
            nextHover = false;
        }
        hoverOpen = nextHover;
        document.body.classList.toggle("pos-nav-hover", hoverOpen && !open);
        if (!open) {
            sidebar.inert = !hoverOpen;
        }
    }

    function scheduleHoverClose() {
        clearHideTimer();
        hideTimer = window.setTimeout(() => {
            if (!open && !sidebar.matches(":hover") && !(hoverZone && hoverZone.matches(":hover"))) {
                setHoverOpen(false);
            }
        }, 220);
    }

    function setSidebarOpen(nextOpen) {
        clearHideTimer();
        const focusWasInSidebar = sidebar.contains(document.activeElement);
        open = nextOpen;
        if (open) {
            hoverOpen = false;
            document.body.classList.remove("pos-nav-hover");
        }
        document.body.classList.toggle("pos-nav-open", open);
        toggleBtn.setAttribute("aria-expanded", String(open));
        if (open) {
            sidebar.inert = false;
            sidebar.setAttribute("role", "dialog");
            sidebar.setAttribute("aria-modal", "true");
            closeBtn.focus();
            content.inert = true;
        } else {
            content.inert = false;
            if (focusWasInSidebar) toggleBtn.focus();
            sidebar.inert = !hoverOpen;
            sidebar.removeAttribute("role");
            sidebar.removeAttribute("aria-modal");
        }
    }

    toggleBtn.addEventListener("click", () => setSidebarOpen(!open));
    closeBtn.addEventListener("click", () => {
        setHoverOpen(false);
        setSidebarOpen(false);
    });
    backdrop.addEventListener("click", () => setSidebarOpen(false));
    mobile.addEventListener("change", () => {
        setHoverOpen(false);
        setSidebarOpen(false);
    });

    if (hoverZone) {
        hoverZone.addEventListener("mouseenter", () => {
            clearHideTimer();
            setHoverOpen(true);
        });
        hoverZone.addEventListener("mouseleave", scheduleHoverClose);
    }

    sidebar.addEventListener("mouseenter", () => {
        if (!mobile.matches) {
            clearHideTimer();
            setHoverOpen(true);
        }
    });
    sidebar.addEventListener("mouseleave", () => {
        if (!mobile.matches && !open) {
            scheduleHoverClose();
        }
    });

    document.addEventListener("mousemove", (event) => {
        if (mobile.matches || open || hoverOpen) return;
        if (event.clientX <= 10) {
            clearHideTimer();
            setHoverOpen(true);
        }
    }, { passive: true });

    document.addEventListener("keydown", (event) => {
        if (event.key === "Escape") {
            if (open) {
                event.preventDefault();
                setSidebarOpen(false);
            } else if (hoverOpen) {
                setHoverOpen(false);
            }
            return;
        }
        if (!open || event.key !== "Tab") return;
        const links = sidebar.querySelectorAll("a[href], button:not(:disabled)");
        const first = links[0];
        const last = links[links.length - 1];
        if (event.shiftKey && document.activeElement === first) {
            event.preventDefault();
            last.focus();
        } else if (!event.shiftKey && document.activeElement === last) {
            event.preventDefault();
            first.focus();
        }
    });

    setSidebarOpen(false);
})();
