(() => {
    const root = document.getElementById('pos-ov-dashboard');
    if (!root) return;

    const dataScript = document.getElementById('pos-ov-initial-data');
    if (!dataScript) return;

    let initial;
    try {
        initial = JSON.parse(dataScript.textContent || '{}');
    } catch {
        return;
    }

    const reportDate = root.dataset.ngay || '';
    const revUrl = root.dataset.revUrl || '';
    const topUrl = root.dataset.topUrl || '';

    const revTotalEl = document.getElementById('ov-rev-total');
    const revRangeEl = document.getElementById('ov-rev-range');
    const revPeriodEl = document.getElementById('ov-rev-period');
    const revChartHost = document.getElementById('ov-rev-chart');
    const revTooltip = document.getElementById('ov-rev-tooltip');
    const revTabBtns = Array.from(root.querySelectorAll('[data-rev-tab]'));
    const revModeBtns = Array.from(root.querySelectorAll('[data-chart-mode]'));

    const topMetricEl = document.getElementById('ov-top-metric');
    const topPeriodEl = document.getElementById('ov-top-period');
    const topRangeEl = document.getElementById('ov-top-range');
    const topHost = document.getElementById('ov-top-chart');

    const state = {
        revData: initial.bieuDoDoanhThu || null,
        topData: initial.topHangBanChay || null,
        revTab: 'theoNgay',
        revMode: 'bar',
        topMetric: 'doanh_thu'
    };

    const numFmt = new Intl.NumberFormat('vi-VN');

    function formatVnd(value) {
        return `${numFmt.format(Math.round(value || 0))} đ`;
    }

    function formatShortMoney(value) {
        const abs = Math.abs(value);
        const sign = value < 0 ? '-' : '';
        if (abs >= 1_000_000_000) {
            const v = abs / 1_000_000_000;
            return `${sign}${v >= 10 || Number.isInteger(v) ? Math.round(v) : v.toFixed(1)} tỷ`;
        }
        if (abs >= 1_000_000) {
            const v = abs / 1_000_000;
            return `${sign}${v >= 10 || Number.isInteger(v) ? Math.round(v) : v.toFixed(1)} tr`;
        }
        if (abs >= 1_000) {
            const v = abs / 1_000;
            return `${sign}${v >= 100 || Number.isInteger(v) ? Math.round(v) : v.toFixed(1)}k`;
        }
        return `${sign}${Math.round(abs)}`;
    }

    function formatDateRange(tu, den) {
        if (!tu || !den) return '';
        const fmt = (iso) => {
            const parts = String(iso).split('-');
            return parts.length === 3 ? `${parts[2]}/${parts[1]}/${parts[0]}` : iso;
        };
        return tu === den ? fmt(tu) : `${fmt(tu)} – ${fmt(den)}`;
    }

    function niceStep(range, targetTicks) {
        if (range <= 0) return 1;
        const rough = range / targetTicks;
        const mag = Math.pow(10, Math.floor(Math.log10(rough)));
        const norm = rough / mag;
        let step;
        if (norm <= 1) step = 1;
        else if (norm <= 2) step = 2;
        else if (norm <= 5) step = 5;
        else step = 10;
        return step * mag;
    }

    function escapeHtml(str) {
        return String(str ?? '')
            .replace(/&/g, '&amp;')
            .replace(/</g, '&lt;')
            .replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;');
    }

    function createSvgEl(tag, attrs = {}) {
        const el = document.createElementNS('http://www.w3.org/2000/svg', tag);
        for (const [k, v] of Object.entries(attrs)) {
            el.setAttribute(k, String(v));
        }
        return el;
    }

    function hideTooltip() {
        if (revTooltip) {
            revTooltip.hidden = true;
        }
    }

    function showTooltip(evt, point) {
        if (!revTooltip || !revChartHost) return;
        revTooltip.innerHTML = `
            <div class="pos-ov-tt-title">${escapeHtml(point.tieuDeChiTiet || point.nhan)}</div>
            <div class="pos-ov-tt-row"><span>Doanh thu bán:</span><strong>${formatVnd(point.doanhThuBan)}</strong></div>
            <div class="pos-ov-tt-row"><span>Đảo &amp; trả hàng:</span><strong>${formatVnd(point.giaTriDaoVaTra)}</strong></div>
            <div class="pos-ov-tt-row is-net"><span>Doanh thu thuần:</span><strong>${formatVnd(point.doanhThuThuan)}</strong></div>
        `;
        revTooltip.hidden = false;
        const hostRect = revChartHost.getBoundingClientRect();
        const ttRect = revTooltip.getBoundingClientRect();
        let left = evt.clientX - hostRect.left + 14;
        let top = evt.clientY - hostRect.top - ttRect.height - 12;
        if (left + ttRect.width > hostRect.width - 8) {
            left = evt.clientX - hostRect.left - ttRect.width - 14;
        }
        if (left < 8) left = 8;
        if (top < 8) top = evt.clientY - hostRect.top + 16;
        revTooltip.style.left = `${left}px`;
        revTooltip.style.top = `${top}px`;
    }

    function renderRevenueChart() {
        if (!revChartHost || !state.revData) return;

        const data = state.revData;
        if (revTotalEl) {
            revTotalEl.textContent = numFmt.format(Math.round(data.tongDoanhThuThuan || 0));
            revTotalEl.title = formatVnd(data.tongDoanhThuThuan || 0);
        }
        if (revRangeEl) {
            revRangeEl.textContent = formatDateRange(data.tuNgay, data.denNgay);
        }

        const points = data[state.revTab] || [];
        revChartHost.innerHTML = '';
        hideTooltip();

        if (!points.length) {
            revChartHost.innerHTML = '<div class="pos-ov-empty">Chưa có dữ liệu doanh thu trong kỳ đã chọn.</div>';
            return;
        }

        const values = points.map((p) => Number(p.doanhThuThuan || 0));
        const hasAnyValue = values.some((v) => v !== 0);

        const rawMax = Math.max(0, ...values);
        const rawMin = Math.min(0, ...values);
        const span = rawMax - rawMin || 100_000;
        const step = niceStep(span, 5);
        const yMax = rawMax === 0 && rawMin === 0 ? step * 4 : Math.ceil(rawMax / step) * step;
        const yMin = rawMin < 0 ? Math.floor(rawMin / step) * step : 0;

        const width = Math.max(revChartHost.clientWidth || 860, 560);
        const height = 310;
        const padLeft = 64;
        const padRight = 20;
        const padTop = 18;
        const padBottom = 36;
        const plotW = width - padLeft - padRight;
        const plotH = height - padTop - padBottom;

        const yScale = (val) => padTop + ((yMax - val) / (yMax - yMin || 1)) * plotH;
        const zeroY = yScale(0);

        const svg = createSvgEl('svg', {
            class: 'pos-ov-svg',
            viewBox: `0 0 ${width} ${height}`,
            role: 'img',
            'aria-label': 'Biểu đồ doanh thu thuần cửa hàng'
        });

        // Horizontal gridlines & Y ticks
        const gridGroup = createSvgEl('g', { class: 'pos-ov-grid' });
        for (let tick = yMin; tick <= yMax + step * 0.001; tick += step) {
            const y = yScale(tick);
            const isZero = Math.abs(tick) < 1e-6;
            gridGroup.appendChild(createSvgEl('line', {
                x1: padLeft,
                x2: width - padRight,
                y1: y,
                y2: y,
                class: isZero ? 'pos-ov-axis-zero' : 'pos-ov-grid-line'
            }));
            const label = createSvgEl('text', {
                x: padLeft - 10,
                y: y + 4,
                'text-anchor': 'end',
                class: 'pos-ov-tick-y'
            });
            label.textContent = formatShortMoney(tick);
            gridGroup.appendChild(label);
        }
        svg.appendChild(gridGroup);

        const slotW = plotW / points.length;
        const barW = Math.max(6, Math.min(34, slotW * 0.54));

        if (state.revMode === 'bar') {
            const barsGroup = createSvgEl('g', { class: 'pos-ov-bars' });
            points.forEach((point, idx) => {
                const val = Number(point.doanhThuThuan || 0);
                const cx = padLeft + slotW * idx + slotW / 2;
                const x = cx - barW / 2;
                const yVal = yScale(val);
                const rectY = val >= 0 ? yVal : zeroY;
                const rectH = Math.abs(yVal - zeroY);

                // Hover hit-zone for full slot so even 0-value bars are inspectable
                const hit = createSvgEl('rect', {
                    x: padLeft + slotW * idx,
                    y: padTop,
                    width: slotW,
                    height: plotH,
                    class: 'pos-ov-hit'
                });
                hit.addEventListener('mousemove', (e) => showTooltip(e, point));
                hit.addEventListener('mouseenter', (e) => showTooltip(e, point));
                hit.addEventListener('mouseleave', hideTooltip);

                if (rectH > 0.5) {
                    const bar = createSvgEl('rect', {
                        x,
                        y: rectY,
                        width: barW,
                        height: Math.max(rectH, 2),
                        rx: 3,
                        ry: 3,
                        class: val >= 0 ? 'pos-ov-bar' : 'pos-ov-bar is-negative'
                    });
                    bar.addEventListener('mousemove', (e) => showTooltip(e, point));
                    bar.addEventListener('mouseenter', (e) => showTooltip(e, point));
                    bar.addEventListener('mouseleave', hideTooltip);
                    barsGroup.appendChild(hit);
                    barsGroup.appendChild(bar);
                } else {
                    barsGroup.appendChild(hit);
                }
            });
            svg.appendChild(barsGroup);
        } else {
            // Line + area trend chart using the exact same real points
            const coords = points.map((p, idx) => ({
                x: padLeft + slotW * idx + slotW / 2,
                y: yScale(Number(p.doanhThuThuan || 0)),
                point: p
            }));

            const defs = createSvgEl('defs');
            const grad = createSvgEl('linearGradient', { id: 'posOvAreaGrad', x1: '0', y1: '0', x2: '0', y2: '1' });
            grad.appendChild(createSvgEl('stop', { offset: '0%', 'stop-color': '#2563eb', 'stop-opacity': '0.26' }));
            grad.appendChild(createSvgEl('stop', { offset: '100%', 'stop-color': '#2563eb', 'stop-opacity': '0.02' }));
            defs.appendChild(grad);
            svg.appendChild(defs);

            if (coords.length > 1) {
                const lineD = coords.map((c, i) => `${i === 0 ? 'M' : 'L'} ${c.x.toFixed(1)} ${c.y.toFixed(1)}`).join(' ');
                const areaD = `${lineD} L ${coords[coords.length - 1].x.toFixed(1)} ${zeroY.toFixed(1)} L ${coords[0].x.toFixed(1)} ${zeroY.toFixed(1)} Z`;
                svg.appendChild(createSvgEl('path', { d: areaD, fill: 'url(#posOvAreaGrad)' }));
                svg.appendChild(createSvgEl('path', { d: lineD, class: 'pos-ov-line-path' }));
            }

            const dotsGroup = createSvgEl('g');
            coords.forEach((c, idx) => {
                const hit = createSvgEl('rect', {
                    x: padLeft + slotW * idx,
                    y: padTop,
                    width: slotW,
                    height: plotH,
                    class: 'pos-ov-hit'
                });
                hit.addEventListener('mousemove', (e) => showTooltip(e, c.point));
                hit.addEventListener('mouseenter', (e) => showTooltip(e, c.point));
                hit.addEventListener('mouseleave', hideTooltip);
                dotsGroup.appendChild(hit);

                const val = Number(c.point.doanhThuThuan || 0);
                const dot = createSvgEl('circle', {
                    cx: c.x,
                    cy: c.y,
                    r: val !== 0 ? 4.2 : 2.6,
                    class: val < 0 ? 'pos-ov-dot is-negative' : 'pos-ov-dot'
                });
                dot.addEventListener('mousemove', (e) => showTooltip(e, c.point));
                dot.addEventListener('mouseenter', (e) => showTooltip(e, c.point));
                dot.addEventListener('mouseleave', hideTooltip);
                dotsGroup.appendChild(dot);
            });
            svg.appendChild(dotsGroup);
        }

        // X-axis labels
        const xGroup = createSvgEl('g', { class: 'pos-ov-x-labels' });
        const labelStep = points.length > 20 && width < 680 ? 2 : 1;
        points.forEach((point, idx) => {
            if (idx % labelStep !== 0 && idx !== points.length - 1) return;
            const cx = padLeft + slotW * idx + slotW / 2;
            const lbl = createSvgEl('text', {
                x: cx,
                y: height - 12,
                'text-anchor': 'middle',
                class: 'pos-ov-tick-x'
            });
            lbl.textContent = point.nhan;
            xGroup.appendChild(lbl);
        });
        svg.appendChild(xGroup);

        revChartHost.appendChild(svg);

        if (!hasAnyValue) {
            const note = document.createElement('p');
            note.className = 'pos-ov-zero-note';
            note.textContent = 'Chưa có phát sinh doanh thu thuần trong kỳ đã chọn.';
            revChartHost.appendChild(note);
        }
    }

    function renderTopProducts() {
        if (!topHost || !state.topData) return;

        const data = state.topData;
        if (topRangeEl) {
            topRangeEl.textContent = formatDateRange(data.tuNgay, data.denNgay);
        }

        const isQty = state.topMetric === 'so_luong';
        const items = isQty ? (data.theoSoLuong || []) : (data.theoDoanhThu || []);

        if (!items.length) {
            topHost.innerHTML = '<div class="pos-ov-empty">Chưa có mặt hàng bán phát sinh trong kỳ đã chọn.</div>';
            return;
        }

        const maxVal = Math.max(...items.map((x) => Number(isQty ? x.soLuongThuan : x.doanhThuThuan) || 0), 1);

        const rowsHtml = items.map((item) => {
            const rawVal = Number(isQty ? item.soLuongThuan : item.doanhThuThuan) || 0;
            const pct = Math.max(2, Math.min(100, (rawVal / maxVal) * 100));
            const valueText = isQty
                ? `${numFmt.format(rawVal)}${item.donViTinh ? ' ' + escapeHtml(item.donViTinh) : ''}`
                : formatShortMoney(rawVal);
            const titleText = `${item.tenHang} (${item.maHang}) · Doanh thu thuần: ${formatVnd(item.doanhThuThuan)} · SL thuần: ${numFmt.format(item.soLuongThuan)}${item.donViTinh ? ' ' + item.donViTinh : ''}`;

            return `
                <div class="pos-ov-hbar-item" title="${escapeHtml(titleText)}">
                    <div class="pos-ov-hbar-name">
                        <span>${escapeHtml(item.tenHang)}</span>
                        <small>${escapeHtml(item.maHang)}</small>
                    </div>
                    <div class="pos-ov-hbar-track">
                        <div class="pos-ov-hbar-fill" style="width: ${pct.toFixed(2)}%"></div>
                        <span class="pos-ov-hbar-val">${valueText}</span>
                    </div>
                </div>
            `;
        }).join('');

        topHost.innerHTML = `<div class="pos-ov-hbar-list">${rowsHtml}</div>`;
    }

    async function fetchJson(url) {
        const res = await fetch(url, { headers: { Accept: 'application/json' } });
        if (!res.ok) throw new Error(`HTTP ${res.status}`);
        return res.json();
    }

    revTabBtns.forEach((btn) => {
        btn.addEventListener('click', () => {
            state.revTab = btn.dataset.revTab || 'theoNgay';
            revTabBtns.forEach((b) => {
                const active = b === btn;
                b.classList.toggle('is-active', active);
                b.setAttribute('aria-selected', active ? 'true' : 'false');
            });
            renderRevenueChart();
        });
    });

    revModeBtns.forEach((btn) => {
        btn.addEventListener('click', () => {
            state.revMode = btn.dataset.chartMode || 'bar';
            revModeBtns.forEach((b) => {
                const active = b === btn;
                b.classList.toggle('is-active', active);
                b.setAttribute('aria-pressed', active ? 'true' : 'false');
            });
            renderRevenueChart();
        });
    });

    if (revPeriodEl) {
        revPeriodEl.addEventListener('change', async () => {
            const ky = revPeriodEl.value;
            root.classList.add('is-loading-rev');
            try {
                const url = `${revUrl}?ngay=${encodeURIComponent(reportDate)}&ky=${encodeURIComponent(ky)}`;
                state.revData = await fetchJson(url);
                renderRevenueChart();
            } catch {
                revChartHost.innerHTML = '<div class="pos-ov-empty">Không tải được dữ liệu biểu đồ doanh thu.</div>';
            } finally {
                root.classList.remove('is-loading-rev');
            }
        });
    }

    if (topMetricEl) {
        topMetricEl.addEventListener('change', () => {
            state.topMetric = topMetricEl.value;
            renderTopProducts();
        });
    }

    if (topPeriodEl) {
        topPeriodEl.addEventListener('change', async () => {
            const ky = topPeriodEl.value;
            root.classList.add('is-loading-top');
            try {
                const url = `${topUrl}?ngay=${encodeURIComponent(reportDate)}&ky=${encodeURIComponent(ky)}`;
                state.topData = await fetchJson(url);
                renderTopProducts();
            } catch {
                topHost.innerHTML = '<div class="pos-ov-empty">Không tải được dữ liệu top hàng bán chạy.</div>';
            } finally {
                root.classList.remove('is-loading-top');
            }
        });
    }

    let resizeTimer = null;
    window.addEventListener('resize', () => {
        clearTimeout(resizeTimer);
        resizeTimer = setTimeout(renderRevenueChart, 120);
    });

    renderRevenueChart();
    renderTopProducts();
})();
