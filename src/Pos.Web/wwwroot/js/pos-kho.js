const vndFormatter = new Intl.NumberFormat('vi-VN', { style: 'currency', currency: 'VND', maximumFractionDigits: 0 });
const numFormatter = new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 0 });

function formatIsoDate(date) {
    const y = date.getFullYear();
    const m = String(date.getMonth() + 1).padStart(2, '0');
    const d = String(date.getDate()).padStart(2, '0');
    return `${y}-${m}-${d}`;
}

function parseIsoDate(value) {
    if (!/^\d{4}-\d{2}-\d{2}$/.test(value || '')) return null;
    const [y, m, d] = value.split('-').map(Number);
    const dt = new Date(y, m - 1, d);
    return dt.getFullYear() === y && dt.getMonth() === m - 1 && dt.getDate() === d ? dt : null;
}

// 1. F5 — Lập & Sửa phiếu nhập (giá tham khảo, gợi ý tự động, cảnh báo giá/hạn/trùng dòng)
const receipt = document.querySelector('[data-kho-receipt]');
if (receipt) {
    const lines = receipt.querySelector('[data-kho-lines]');
    const add = receipt.querySelector('[data-kho-add]');
    const template = receipt.querySelector('[data-kho-template]');
    const total = receipt.querySelector('[data-kho-total]');
    const warnBox = receipt.querySelector('[data-kho-receipt-warnings]');
    const dueInput = receipt.querySelector('[data-kho-due-date]');
    const dueHint = receipt.querySelector('[data-kho-due-hint]');
    const todayIso = receipt.dataset.khoToday || formatIsoDate(new Date());
    const todayDate = parseIsoDate(todayIso) || new Date();

    function wholeNumber(field) {
        return field && field.validity.valid && /^[0-9]+$/.test(field.value) ? BigInt(field.value) : 0n;
    }

    function updateDueDateHint() {
        if (!dueInput || !dueHint) return;
        const val = dueInput.value.trim();
        dueHint.hidden = true;
        dueHint.className = 'kho-inline-note';
        dueHint.textContent = '';
        if (!val) return;
        const selected = parseIsoDate(val);
        if (!selected) return;
        const diffDays = Math.round((selected - todayDate) / 86400000);
        if (diffDays < 0) {
            dueHint.textContent = `Hạn thanh toán đang ở quá khứ (${Math.abs(diffDays)} ngày trước hôm nay). Vui lòng chọn ngày từ hôm nay trở đi.`;
            dueHint.classList.add('is-danger');
            dueHint.hidden = false;
        } else if (diffDays > 365) {
            dueHint.textContent = `Hạn thanh toán cách hôm nay ${numFormatter.format(diffDays)} ngày (hơn 1 năm) — vui lòng kiểm tra lại năm.`;
            dueHint.classList.add('is-warn');
            dueHint.hidden = false;
        }
    }

    receipt.querySelectorAll('[data-kho-due-offset]').forEach(btn => {
        btn.addEventListener('click', () => {
            if (!dueInput) return;
            const offset = btn.dataset.khoDueOffset;
            if (!offset) {
                dueInput.value = '';
            } else {
                const target = new Date(todayDate.getFullYear(), todayDate.getMonth(), todayDate.getDate() + Number(offset));
                dueInput.value = formatIsoDate(target);
            }
            updateDueDateHint();
            updateLines();
        });
    });

    if (dueInput) {
        dueInput.addEventListener('input', () => { updateDueDateHint(); updateLines(); });
        dueInput.addEventListener('change', () => { updateDueDateHint(); updateLines(); });
    }

    function applyProductSelection(row, autoFillPrice) {
        const select = row.querySelector('[data-kho-field="MaHang"]');
        const priceInput = row.querySelector('[data-kho-field="DonGia"]');
        const qtyInput = row.querySelector('[data-kho-field="SoLuong"]');
        const option = select?.selectedOptions?.[0];
        if (!option || !option.value) return;

        if (qtyInput && !qtyInput.value) {
            qtyInput.value = '1';
        }
        if (autoFillPrice && priceInput) {
            const lastPrice = option.dataset.giaNhap;
            if (lastPrice !== undefined && lastPrice !== '') {
                priceInput.value = lastPrice;
            }
        }
    }

    function updateLines() {
        const rows = [...lines.rows];
        let sum = 0n;
        const itemCounts = new Map();
        rows.forEach(row => {
            const code = row.querySelector('[data-kho-field="MaHang"]')?.value || '';
            if (code) itemCounts.set(code, (itemCounts.get(code) || 0) + 1);
        });

        const summaryWarnings = [];
        let highPriceCount = 0;
        let zeroPriceCount = 0;
        let duplicateCount = 0;

        rows.forEach((row, index) => {
            row.querySelectorAll('[data-kho-field]').forEach(field => {
                field.name = 'Dongs[' + index + '].' + field.dataset.khoField;
                field.removeAttribute('id');
            });

            const select = row.querySelector('[data-kho-field="MaHang"]');
            const qtyField = row.querySelector('[data-kho-field="SoLuong"]');
            const priceField = row.querySelector('[data-kho-field="DonGia"]');
            const metaEl = row.querySelector('[data-kho-item-meta]');
            const dupEl = row.querySelector('[data-kho-dup-warn]');
            const unitEl = row.querySelector('[data-kho-unit]');
            const previewEl = row.querySelector('[data-kho-price-preview]');
            const useRefBtn = row.querySelector('[data-kho-use-ref]');
            const priceWarnEl = row.querySelector('[data-kho-price-warn]');
            const lineTotalEl = row.querySelector('[data-kho-line-total]');

            const option = select?.selectedOptions?.[0];
            const hasItem = Boolean(option && option.value);
            const dvt = hasItem ? (option.dataset.dvt || '') : '';
            const ton = hasItem && option.dataset.ton !== undefined ? Number(option.dataset.ton) : null;
            const giaBan = hasItem && option.dataset.giaBan !== undefined && option.dataset.giaBan !== '' ? BigInt(option.dataset.giaBan) : null;
            const giaNhap = hasItem && option.dataset.giaNhap !== undefined && option.dataset.giaNhap !== '' ? BigInt(option.dataset.giaNhap) : null;

            if (unitEl) unitEl.textContent = dvt;
            if (metaEl) {
                if (hasItem) {
                    const parts = [];
                    if (dvt) parts.push(`ĐVT: ${dvt}`);
                    if (ton !== null && !Number.isNaN(ton)) parts.push(`Tồn hiện tại: ${numFormatter.format(ton)}`);
                    if (giaBan !== null) parts.push(`Giá bán: ${vndFormatter.format(giaBan)}`);
                    parts.push(giaNhap !== null ? `Nhập gần nhất: ${vndFormatter.format(giaNhap)}` : 'Chưa có lịch sử nhập');
                    metaEl.textContent = parts.join(' · ');
                } else {
                    metaEl.textContent = '';
                }
            }

            const isDuplicate = hasItem && (itemCounts.get(option.value) || 0) > 1;
            if (dupEl) {
                dupEl.hidden = !isDuplicate;
                dupEl.textContent = isDuplicate ? 'Mặt hàng này bị trùng với một dòng khác trên phiếu.' : '';
            }
            if (isDuplicate) duplicateCount++;

            const hasPriceText = priceField && priceField.value.trim() !== '' && /^[0-9]+$/.test(priceField.value.trim());
            const price = hasPriceText ? BigInt(priceField.value.trim()) : 0n;
            const quantity = wholeNumber(qtyField);
            const lineSum = quantity * price;
            sum += lineSum;

            if (lineTotalEl) lineTotalEl.textContent = vndFormatter.format(lineSum);
            if (previewEl) previewEl.textContent = hasPriceText ? vndFormatter.format(price) : '';

            if (useRefBtn) {
                const showUseRef = giaNhap !== null && (!hasPriceText || price !== giaNhap);
                useRefBtn.hidden = !showUseRef;
                if (showUseRef) {
                    useRefBtn.textContent = `Dùng giá nhập gần nhất (${vndFormatter.format(giaNhap)})`;
                }
            }

            row.classList.remove('kho-row-warn');
            if (priceWarnEl) {
                priceWarnEl.hidden = true;
                priceWarnEl.className = 'kho-inline-note';
                priceWarnEl.textContent = '';
            }
            if (hasItem && hasPriceText) {
                if (giaBan !== null && price > giaBan) {
                    highPriceCount++;
                    row.classList.add('kho-row-warn');
                    if (priceWarnEl) {
                        priceWarnEl.textContent = `Đơn giá nhập (${vndFormatter.format(price)}) cao hơn giá bán hiện hành (${vndFormatter.format(giaBan)})!`;
                        priceWarnEl.classList.add('is-danger');
                        priceWarnEl.hidden = false;
                    }
                } else if (price === 0n) {
                    zeroPriceCount++;
                    if (priceWarnEl) {
                        priceWarnEl.textContent = 'Đơn giá bằng 0 ₫ (hàng khuyến mãi / tặng kèm?).';
                        priceWarnEl.classList.add('is-warn');
                        priceWarnEl.hidden = false;
                    }
                }
            }

            row.querySelector('[data-kho-remove]').disabled = rows.length === 1;
        });

        add.disabled = rows.length >= 100;
        total.value = vndFormatter.format(sum);

        if (duplicateCount > 0) summaryWarnings.push('Có mặt hàng bị chọn trùng trên nhiều dòng.');
        if (highPriceCount > 0) summaryWarnings.push(`Có ${highPriceCount} dòng có đơn giá nhập cao hơn giá bán hiện hành.`);
        if (zeroPriceCount > 0) summaryWarnings.push(`Có ${zeroPriceCount} dòng có đơn giá bằng 0 ₫.`);
        if (dueHint && !dueHint.hidden && dueHint.textContent) summaryWarnings.push(dueHint.textContent);

        if (warnBox) {
            if (summaryWarnings.length > 0) {
                warnBox.hidden = false;
                warnBox.textContent = 'Lưu ý trước khi lưu: ' + summaryWarnings.join(' ');
            } else {
                warnBox.hidden = true;
                warnBox.textContent = '';
            }
        }
    }

    add.addEventListener('click', () => {
        lines.append(template.content.cloneNode(true));
        updateLines();
        lines.rows[lines.rows.length - 1].querySelector('select').focus();
    });

    lines.addEventListener('click', event => {
        const removeBtn = event.target.closest('[data-kho-remove]');
        if (removeBtn && lines.rows.length > 1) {
            removeBtn.closest('tr').remove();
            updateLines();
            add.focus();
            return;
        }
        const useRefBtn = event.target.closest('[data-kho-use-ref]');
        if (useRefBtn) {
            const row = useRefBtn.closest('tr');
            const option = row?.querySelector('[data-kho-field="MaHang"]')?.selectedOptions?.[0];
            const priceField = row?.querySelector('[data-kho-field="DonGia"]');
            if (option?.dataset.giaNhap && priceField) {
                priceField.value = option.dataset.giaNhap;
                updateLines();
                priceField.focus();
            }
        }
    });

    lines.addEventListener('change', event => {
        const select = event.target.closest('[data-kho-field="MaHang"]');
        if (select) {
            const row = select.closest('tr');
            applyProductSelection(row, true);
            updateLines();
        }
    });

    lines.addEventListener('input', updateLines);

    receipt.addEventListener('submit', event => {
        const highPriceRows = [...lines.rows].filter(row => row.classList.contains('kho-row-warn'));
        if (highPriceRows.length > 0) {
            const ok = window.confirm(
                `Có ${highPriceRows.length} dòng mặt hàng có đơn giá nhập cao hơn giá bán hiện hành. Bạn chắc chắn vẫn muốn lưu phiếu nháp này?`
            );
            if (!ok) {
                event.preventDefault();
                highPriceRows[0].querySelector('[data-kho-field="DonGia"]')?.focus();
            }
        }
    });

    updateDueDateHint();
    updateLines();
}

// 2. F5 — Chi trả NCC (chọn nguồn chi, điền nhanh dư nợ & xác nhận trước khi ghi)
const payment = document.querySelector('[data-kho-payment]');
if (payment) {
    const source = payment.querySelector('[data-kho-source]');
    const shift = payment.querySelector('[data-kho-shift]');
    const method = payment.elements.PhuongThuc;
    const amountInput = payment.elements.SoTien;
    const payFullBtn = payment.querySelector('[data-kho-pay-full]');
    function updateSource() {
        const usesShift = source.value === 'KetCa';
        shift.disabled = !usesShift;
        shift.required = usesShift;
        method.querySelector('[value="ChuyenKhoan"]').disabled = usesShift;
        if (usesShift) method.value = 'TienMat';
        else shift.value = '';
    }
    source.addEventListener('change', updateSource);
    updateSource();

    payFullBtn?.addEventListener('click', () => {
        if (amountInput && payFullBtn.dataset.khoPayFull) {
            amountInput.value = payFullBtn.dataset.khoPayFull;
            amountInput.dispatchEvent(new Event('input', { bubbles: true }));
            amountInput.focus();
        }
    });

    payment.addEventListener('submit', event => {
        const maPhieu = payment.dataset.khoPaymentConfirm;
        if (!maPhieu || !amountInput) return;
        const val = amountInput.value.trim();
        if (!/^[0-9]+$/.test(val)) return;
        const tien = vndFormatter.format(BigInt(val));
        const nguon = source.value === 'KetCa' ? 'Két ca' : 'Quỹ cửa hàng';
        const pt = method.value === 'TienMat' ? 'Tiền mặt' : 'Chuyển khoản';
        if (!window.confirm(`Xác nhận ghi khoản trả ${tien} cho phiếu nhập ${maPhieu} (${pt} · ${nguon})?`)) {
            event.preventDefault();
        }
    });
}

// 2b. Xem trước định dạng VND cho các ô nhập tiền độc lập (F2 Giá bán, F5 Trả NCC, F7 Thu chi)
document.querySelectorAll('[data-kho-vnd-input]').forEach(input => {
    const container = input.closest('div') || input.parentElement;
    const preview = container?.querySelector('[data-kho-vnd-preview]');
    const warnEl = container?.querySelector('[data-kho-sell-warn]');
    const refCostRaw = input.dataset.khoRefCost || '';
    const refCost = /^[0-9]+$/.test(refCostRaw) ? BigInt(refCostRaw) : null;

    function updateVnd() {
        const raw = input.value.trim();
        const valid = /^[0-9]+$/.test(raw);
        if (preview) preview.textContent = valid ? vndFormatter.format(BigInt(raw)) : '';
        if (warnEl) {
            warnEl.hidden = true;
            warnEl.className = 'kho-inline-note';
            warnEl.textContent = '';
            if (valid) {
                const amount = BigInt(raw);
                if (amount === 0n) {
                    warnEl.textContent = 'Giá bán đang bằng 0 ₫ — vui lòng kiểm tra lại.';
                    warnEl.classList.add('is-warn');
                    warnEl.hidden = false;
                } else if (refCost !== null && amount < refCost) {
                    warnEl.textContent = `Giá bán (${vndFormatter.format(amount)}) đang thấp hơn giá nhập gần nhất (${vndFormatter.format(refCost)})!`;
                    warnEl.classList.add('is-danger');
                    warnEl.hidden = false;
                }
            }
        }
    }

    input.addEventListener('input', updateVnd);
    updateVnd();
});

document.addEventListener('click', event => {
    if (event.target.closest('.pos-denom-btn, #pos-fill-cash-remaining, #pos-fill-transfer-remaining, .pos-mode-btn')) {
        window.setTimeout(() => {
            document.querySelectorAll('[data-kho-vnd-input]').forEach(el => {
                el.dispatchEvent(new Event('input'));
            });
        }, 0);
    }
});

// 2c. F1 — Hiện/ẩn mật khẩu trên form Tài khoản
document.querySelectorAll('[data-kho-pw-toggle]').forEach(btn => {
    const input = btn.closest('.kho-pw-row')?.querySelector('[data-kho-pw-input]');
    if (!input) return;
    btn.addEventListener('click', () => {
        const showing = input.type === 'text';
        input.type = showing ? 'password' : 'text';
        btn.textContent = showing ? 'Hiện' : 'Ẩn';
    });
});

// 2d. F1 — Phân quyền vai trò (đếm số quyền, tìm nhanh, chọn/bỏ theo nhóm)
const permForm = document.querySelector('[data-kho-permissions]');
if (permForm) {
    const countEl = permForm.querySelector('[data-kho-perm-count]');
    const searchEl = permForm.querySelector('[data-kho-perm-search]');
    const boxes = [...permForm.querySelectorAll('[data-kho-perm-box]')];
    const items = [...permForm.querySelectorAll('[data-kho-perm-item]')];

    function updatePermCount() {
        const checked = boxes.filter(b => b.checked).length;
        if (countEl) countEl.textContent = `Đang chọn ${checked} / ${boxes.length}`;
    }

    searchEl?.addEventListener('input', () => {
        const kw = (searchEl.value || '').trim().toLowerCase();
        items.forEach(item => {
            item.hidden = Boolean(kw) && !(item.dataset.search || '').includes(kw);
        });
    });

    permForm.addEventListener('change', event => {
        if (event.target.matches('[data-kho-perm-box]')) updatePermCount();
    });

    permForm.addEventListener('click', event => {
        const allBtn = event.target.closest('[data-kho-perm-group-all]');
        const noneBtn = event.target.closest('[data-kho-perm-group-none]');
        if (!allBtn && !noneBtn) return;
        const group = (allBtn || noneBtn).closest('[data-kho-perm-group]');
        group?.querySelectorAll('[data-kho-perm-box]').forEach(box => {
            if (!box.disabled) box.checked = Boolean(allBtn);
        });
        updatePermCount();
    });

    updatePermCount();
}

// 3. Bộ chọn nhanh khoảng ngày (Sổ nhập, Thẻ kho, Báo cáo Kho)
document.querySelectorAll('[data-kho-date-range]').forEach(form => {
    const fromInput = form.querySelector('[data-kho-date-from]');
    const toInput = form.querySelector('[data-kho-date-to]');
    if (!fromInput || !toInput) return;

    form.querySelectorAll('[data-kho-range]').forEach(btn => {
        btn.addEventListener('click', () => {
            const mode = btn.dataset.khoRange;
            const now = new Date();
            const today = new Date(now.getFullYear(), now.getMonth(), now.getDate());
            if (mode === 'clear') {
                fromInput.value = '';
                toInput.value = '';
            } else if (mode === 'today') {
                fromInput.value = formatIsoDate(today);
                toInput.value = formatIsoDate(today);
            } else if (mode === '7d') {
                const start = new Date(today.getFullYear(), today.getMonth(), today.getDate() - 6);
                fromInput.value = formatIsoDate(start);
                toInput.value = formatIsoDate(today);
            } else if (mode === 'month') {
                const start = new Date(today.getFullYear(), today.getMonth(), 1);
                fromInput.value = formatIsoDate(start);
                toInput.value = formatIsoDate(today);
            } else if (mode === 'prev-month') {
                const start = new Date(today.getFullYear(), today.getMonth() - 1, 1);
                const end = new Date(today.getFullYear(), today.getMonth(), 0);
                fromInput.value = formatIsoDate(start);
                toInput.value = formatIsoDate(end);
            }
            form.requestSubmit();
        });
    });
});

// 4. F6 — Lập phiếu kiểm kê (tìm kiếm, lọc nhóm, chọn tất cả, đếm đã chọn)
const picker = document.querySelector('[data-kho-stocktake-picker]');
if (picker) {
    const searchInput = picker.querySelector('[data-kho-pick-search]');
    const groupSelect = picker.querySelector('[data-kho-pick-group]');
    const pickAllBtn = picker.querySelector('[data-kho-pick-all]');
    const pickNoneBtn = picker.querySelector('[data-kho-pick-none]');
    const countEl = picker.querySelector('[data-kho-pick-count]');
    const errEl = picker.querySelector('[data-kho-pick-error]');
    const rows = [...picker.querySelectorAll('[data-kho-pick-row]')];

    function updatePickerCount() {
        const selected = rows.filter(r => r.querySelector('[data-kho-pick-box]')?.checked).length;
        if (countEl) countEl.textContent = `Đã chọn ${selected} / ${rows.length}`;
        if (errEl && selected > 0) errEl.hidden = true;
    }

    function applyFilter() {
        const keyword = (searchInput?.value || '').trim().toLowerCase();
        const group = groupSelect?.value || '';
        rows.forEach(row => {
            const matchGroup = !group || row.dataset.group === group;
            const matchKey = !keyword || (row.dataset.search || '').includes(keyword);
            row.hidden = !(matchGroup && matchKey);
        });
    }

    searchInput?.addEventListener('input', applyFilter);
    groupSelect?.addEventListener('change', applyFilter);

    pickAllBtn?.addEventListener('click', () => {
        rows.forEach(row => {
            if (!row.hidden) {
                const box = row.querySelector('[data-kho-pick-box]');
                if (box) box.checked = true;
            }
        });
        updatePickerCount();
    });

    pickNoneBtn?.addEventListener('click', () => {
        rows.forEach(row => {
            const box = row.querySelector('[data-kho-pick-box]');
            if (box) box.checked = false;
        });
        updatePickerCount();
    });

    picker.addEventListener('click', event => {
        const row = event.target.closest('[data-kho-pick-row]');
        if (!row || event.target.matches('input[type="checkbox"]')) return;
        const box = row.querySelector('[data-kho-pick-box]');
        if (box) {
            box.checked = !box.checked;
            updatePickerCount();
        }
    });

    picker.addEventListener('change', event => {
        if (event.target.matches('[data-kho-pick-box]')) updatePickerCount();
    });

    picker.addEventListener('submit', event => {
        const selected = rows.filter(r => r.querySelector('[data-kho-pick-box]')?.checked).length;
        if (selected === 0) {
            event.preventDefault();
            if (errEl) {
                errEl.textContent = 'Chọn ít nhất một mặt hàng trước khi lập phiếu kiểm kê.';
                errEl.hidden = false;
            }
        }
    });

    applyFilter();
    updatePickerCount();
}

// 5. F6 — Chi tiết phiếu kiểm kê (tính chênh lệch tức thời, khớp tồn nhanh, đánh dấu giải trình)
const stocktakeForm = document.querySelector('[data-kho-stocktake]');
if (stocktakeForm) {
    const countRows = [...stocktakeForm.querySelectorAll('[data-kho-count-row]')];
    const statsEl = stocktakeForm.querySelector('[data-kho-stocktake-stats]');
    const fillMatchEmptyBtn = stocktakeForm.querySelector('[data-kho-fill-match-empty]');

    function updateStocktake() {
        let counted = 0;
        let diffRows = 0;
        let missingReason = 0;

        countRows.forEach(row => {
            const book = Number(row.dataset.book || '0');
            const input = row.querySelector('[data-kho-count-input]');
            const diffEl = row.querySelector('[data-kho-diff]');
            const reasonEl = row.querySelector('[data-kho-reason-input]');
            const reasonHint = row.querySelector('[data-kho-reason-hint]');
            if (!input || !diffEl) return;

            const raw = input.value.trim();
            const isValid = raw !== '' && /^[0-9]+$/.test(raw);
            diffEl.classList.remove('kho-positive', 'kho-negative');
            reasonEl?.classList.remove('kho-input-warn');
            if (reasonHint) reasonHint.hidden = true;

            if (!isValid) {
                diffEl.textContent = '—';
                return;
            }

            counted++;
            const actual = Number(raw);
            const diff = actual - book;
            diffEl.textContent = (diff > 0 ? '+' : '') + numFormatter.format(diff);
            if (diff > 0) diffEl.classList.add('kho-positive');
            else if (diff < 0) diffEl.classList.add('kho-negative');

            if (diff !== 0) {
                diffRows++;
                if (reasonEl && reasonEl.value.trim() === '') {
                    missingReason++;
                    reasonEl.classList.add('kho-input-warn');
                    if (reasonHint) reasonHint.hidden = false;
                }
            }
        });

        if (statsEl) {
            const parts = [
                `Đã đếm: ${counted}/${countRows.length} mặt hàng`,
                `Có chênh lệch: ${diffRows} dòng`
            ];
            if (missingReason > 0) {
                parts.push(`Chưa giải trình: ${missingReason} dòng`);
            }
            statsEl.textContent = parts.join(' · ');
            statsEl.classList.toggle('is-warn', missingReason > 0);
        }
        return { counted, total: countRows.length, diffRows, missingReason };
    }

    stocktakeForm.addEventListener('input', event => {
        if (event.target.matches('[data-kho-count-input], [data-kho-reason-input]')) {
            updateStocktake();
        }
    });

    stocktakeForm.addEventListener('click', event => {
        const matchBtn = event.target.closest('[data-kho-match-row]');
        if (matchBtn) {
            const row = matchBtn.closest('[data-kho-count-row]');
            const input = row?.querySelector('[data-kho-count-input]');
            if (row && input) {
                input.value = row.dataset.book || '0';
                updateStocktake();
            }
        }
    });

    fillMatchEmptyBtn?.addEventListener('click', () => {
        countRows.forEach(row => {
            const input = row.querySelector('[data-kho-count-input]');
            if (input && input.value.trim() === '') {
                input.value = row.dataset.book || '0';
            }
        });
        updateStocktake();
    });

    stocktakeForm.addEventListener('submit', event => {
        const submitter = event.submitter;
        if (submitter && submitter.matches('[data-kho-submit-review]')) {
            const state = updateStocktake();
            if (state.counted === state.total && state.missingReason === 0) {
                const ok = window.confirm(
                    `Gửi duyệt phiếu kiểm với ${state.counted}/${state.total} mặt hàng đã đếm (${state.diffRows} dòng có chênh lệch)? Sau khi gửi duyệt bạn không thể chỉnh sửa phiếu.`
                );
                if (!ok) event.preventDefault();
            }
        }
    });

    updateStocktake();
}

// 6. Hộp thoại xác nhận thao tác quan trọng (Xác nhận nhập kho, Duyệt kiểm kho, Hủy phiếu)
document.querySelectorAll('form[data-kho-confirm]').forEach(form => {
    form.addEventListener('submit', event => {
        const message = form.dataset.khoConfirm;
        if (message && !window.confirm(message)) {
            event.preventDefault();
        }
    });
});
