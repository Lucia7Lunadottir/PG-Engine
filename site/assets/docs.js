// Поиск по всему сайту (assets/search.js пишет build.py), фильтр меню, меню на телефоне и подсветка
// текущего раздела в «На этой странице». Без библиотек.
(() => {
    const root = document.currentScript.dataset.root || "";
    const input = document.querySelector(".Search input");
    const box = document.querySelector(".Results");
    let index = null, chosen = 0;

    // Индекс грузится при первом поиске: подключаем assets/search.js, он кладёт данные в window.PG_SEARCH.
    const load = () => index ? Promise.resolve(index) : new Promise((done, fail) => {
        const script = document.createElement("script");
        script.src = root + "assets/search.js";
        script.onload = () => done(index = window.PG_SEARCH || []);
        script.onerror = fail;
        document.head.appendChild(script);
    });
    const esc = s => s.replace(/[&<>"]/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;" })[c]);

    // Выше — совпадение в начале названия, потом в названии, потом в тексте. Все слова запроса должны найтись.
    function score(item, words) {
        const title = item.t.toLowerCase(), text = item.x.toLowerCase();
        let total = 0;
        for (const w of words) {
            if (title.startsWith(w)) total += 100;
            else if (title.includes(w)) total += 40;
            else if (text.includes(w)) total += 5;
            else return 0;
        }
        return total - title.length / 50;
    }

    function snippet(item, word) {
        const at = item.x.toLowerCase().indexOf(word);
        if (at < 0) return esc(item.k);
        const part = item.x.slice(Math.max(0, at - 50), at + 90);
        return esc(item.k) + " · …" + esc(part).replace(new RegExp(word.replace(/[.*+?^${}()|[\]\\]/g, "\\$&"), "ig"), m => `<b>${m}</b>`) + "…";
    }

    function show() {
        const query = input.value.trim().toLowerCase();
        if (!query) { box.hidden = true; return; }
        load().then(data => {
            const words = query.split(/\s+/);
            const found = data.map(item => [score(item, words), item]).filter(p => p[0] > 0)
                .sort((a, b) => b[0] - a[0]).slice(0, 30);
            chosen = 0;
            box.innerHTML = found.length
                ? found.map(([, item], i) => `<a href="${root}${item.u}"${i === 0 ? ' class="On"' : ""}>${esc(item.t)}<small>${snippet(item, words[0])}</small></a>`).join("")
                : '<a>Ничего не нашлось</a>';
            box.hidden = false;
        });
    }

    if (input) {
        input.addEventListener("input", show);
        input.addEventListener("focus", show);
        input.addEventListener("keydown", e => {
            const links = [...box.querySelectorAll("a[href]")];
            if (e.key === "Escape") { box.hidden = true; input.blur(); }
            if (!links.length) return;
            if (e.key === "ArrowDown" || e.key === "ArrowUp") {
                e.preventDefault();
                links[chosen].classList.remove("On");
                chosen = (chosen + (e.key === "ArrowDown" ? 1 : -1) + links.length) % links.length;
                links[chosen].classList.add("On");
                links[chosen].scrollIntoView({ block: "nearest" });
            }
            if (e.key === "Enter") location.href = links[chosen].href;
        });
        document.addEventListener("click", e => { if (!e.target.closest(".Search")) box.hidden = true; });
        document.addEventListener("keydown", e => {         // «/» — сразу в поиск, как на docs.unity
            if (e.key === "/" && document.activeElement.tagName !== "INPUT") { e.preventDefault(); input.focus(); }
        });
    }

    // Фильтр меню: прячет страницы, в названии которых нет слова, и раскрывает группы с найденным.
    const filter = document.querySelector(".Filter");
    filter?.addEventListener("input", () => {
        const word = filter.value.trim().toLowerCase();
        for (const group of document.querySelectorAll(".Menu details")) {
            let any = false;
            for (const link of group.querySelectorAll("a")) {
                const hit = !word || link.textContent.toLowerCase().includes(word);
                link.hidden = !hit;
                any ||= hit;
            }
            group.hidden = !any;
            if (word) group.open = any;
        }
    });

    document.querySelector(".MenuButton")?.addEventListener("click", () => document.body.classList.toggle("MenuOpen"));
    document.querySelector(".Menu [aria-current]")?.scrollIntoView({ block: "center" });

    // «На этой странице»: подсветить раздел, который сейчас читают.
    const toc = [...document.querySelectorAll(".Toc a")];
    if (toc.length) {
        const heads = toc.map(a => document.getElementById(decodeURIComponent(a.hash.slice(1)))).filter(Boolean);
        const mark = () => {
            let current = heads[0];
            for (const h of heads) if (h.getBoundingClientRect().top < 120) current = h;
            toc.forEach(a => a.classList.toggle("On", current && a.hash.slice(1) === current.id));
        };
        addEventListener("scroll", mark, { passive: true });
        mark();
    }
})();
