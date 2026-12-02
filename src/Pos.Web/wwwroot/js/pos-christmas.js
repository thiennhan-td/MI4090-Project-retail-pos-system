(function () {
    const LIGHTS_KEY = "pos-xmas-lights";
    const hero = document.getElementById("pos-home-hero");
    const starBtn = document.getElementById("pos-xmas-star-btn");
    const giftBtn = document.getElementById("pos-xmas-gift-btn");
    const card = document.getElementById("pos-xmas-card");
    const cardClose = document.getElementById("pos-xmas-card-close");

    if (!hero || !starBtn) return;

    const tiers = [1, 2, 3, 4].map((n) => hero.querySelector(`[data-xmas-tier="${n}"]`)).filter(Boolean);
    const eaves = hero.querySelector(".pos-xmas-eaves-lights");
    const reduceMotionQuery = window.matchMedia("(prefers-reduced-motion: reduce)");

    let isLit = false;
    let activeTimers = [];

    function clearTimers() {
        for (const id of activeTimers) {
            window.clearTimeout(id);
        }
        activeTimers = [];
    }

    function applyImmediateLights(lit) {
        clearTimers();
        isLit = lit;
        hero.classList.toggle("is-lights-on", lit);
        starBtn.setAttribute("aria-pressed", String(lit));
        for (const tier of tiers) {
            tier.classList.toggle("is-lit", lit);
        }
        eaves?.classList.toggle("is-lit", lit);
    }

    function toggleLights() {
        const nextLit = !isLit;
        localStorage.setItem(LIGHTS_KEY, nextLit ? "on" : "off");

        if (!nextLit || reduceMotionQuery.matches) {
            applyImmediateLights(nextLit);
            return;
        }

        // Sequential bottom-to-top cascade (~1s total), safe against rapid clicks
        clearTimers();
        isLit = true;
        starBtn.setAttribute("aria-pressed", "true");
        hero.classList.remove("is-lights-on");
        eaves?.classList.remove("is-lit");
        for (const tier of tiers) {
            tier.classList.remove("is-lit");
        }

        const stepMs = 210;
        tiers.forEach((tier, idx) => {
            const id = window.setTimeout(() => {
                tier.classList.add("is-lit");
            }, idx * stepMs);
            activeTimers.push(id);
        });

        const starId = window.setTimeout(() => {
            hero.classList.add("is-lights-on");
        }, tiers.length * stepMs);
        activeTimers.push(starId);

        const eavesId = window.setTimeout(() => {
            eaves?.classList.add("is-lit");
        }, tiers.length * stepMs + 140);
        activeTimers.push(eavesId);
    }

    // Restore persisted state immediately on load
    applyImmediateLights(localStorage.getItem(LIGHTS_KEY) === "on");

    starBtn.addEventListener("click", toggleLights);

    // Gift box + in-scene greeting card
    if (giftBtn && card) {
        let giftOpen = false;

        function setGiftOpen(nextOpen, returnFocus) {
            giftOpen = nextOpen;
            giftBtn.classList.toggle("is-open", giftOpen);
            giftBtn.setAttribute("aria-expanded", String(giftOpen));
            card.hidden = !giftOpen;
            if (!giftOpen && returnFocus) {
                giftBtn.focus();
            }
        }

        giftBtn.addEventListener("click", () => setGiftOpen(!giftOpen, false));
        cardClose?.addEventListener("click", () => setGiftOpen(false, true));
        document.addEventListener("keydown", (event) => {
            if (event.key === "Escape" && giftOpen) {
                event.preventDefault();
                setGiftOpen(false, true);
            }
        });
    }

    // Ornaments: gentle 1-beat sway on hover (no pointer cursor, respects reduced motion)
    const ornaments = hero.querySelectorAll(".pos-xmas-ornament");
    for (const orb of ornaments) {
        orb.addEventListener("mouseenter", () => {
            if (reduceMotionQuery.matches) return;
            orb.classList.remove("is-swaying");
            void orb.getBoundingClientRect();
            orb.classList.add("is-swaying");
        });
        orb.addEventListener("animationend", () => {
            orb.classList.remove("is-swaying");
        });
    }
})();
