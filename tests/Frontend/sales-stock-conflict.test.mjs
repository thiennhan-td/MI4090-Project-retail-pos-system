import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { runInNewContext } from 'node:vm';

const source = readFileSync(new URL('../../src/Pos.Web/wwwroot/js/pos-sales.js', import.meta.url), 'utf8');

test('insufficient stock is a business result: shows error and unlocks confirmation without retry state', async () => {
    const elements = new Map();
    const requests = [];
    function element() {
        return {
            dataset: {}, handlers: {}, style: {}, value: '', validity: { badInput: false },
            classList: { add() {}, remove() {}, toggle() {} },
            append() {}, appendChild() {}, replaceChildren() {}, focus() {}, setAttribute() {},
            querySelector: () => ({ value: 'token' }), querySelectorAll: () => [],
            addEventListener(name, handler) { this.handlers[name] = handler; }
        };
    }
    function getElementById(id) {
        if (id === 'pos-saved-draft') return null;
        if (!elements.has(id)) elements.set(id, element());
        return elements.get(id);
    }
    getElementById('pos-sales-app').dataset = {
        canConfirm: 'true', canSave: 'true', currentShift: 'CA-001', requestId: 'race-001',
        saveUrl: '/BanHang/LuuNhap', confirmUrl: '/BanHang/XacNhanBan'
    };
    getElementById('pos-shift-open-toggle').checked = true;
    const product = element();
    product.dataset = { maHang: 'SP-SUA', tenHang: 'Sữa', dvt: 'Hộp', gia: '25000', ton: '1' };
    runInNewContext(source, {
        AbortController,
        document: { getElementById, createElement: element, querySelectorAll: selector => selector === '.pos-product-card' ? [product] : [] },
        window: { setTimeout: () => 1, clearTimeout() {}, addEventListener() {} },
        sessionStorage: { getItem: () => null, setItem() {}, removeItem() {} },
        fetch: async (url, options) => {
            requests.push(JSON.parse(options.body));
            return { status: 400, ok: false, headers: { get: () => 'application/json' },
                json: async () => ({ ok: false, field: 'cart', message: 'Mặt hàng SP-SUA không đủ tồn.' }) };
        }
    });
    product.handlers.click();
    getElementById('pos-cash-given').value = '25000';
    await getElementById('pos-btn-confirm').handlers.click();
    assert.equal(requests.length, 1);
    assert.match(getElementById('pos-cart-error').textContent, /không đủ tồn/);
    assert.equal(getElementById('pos-btn-confirm').disabled, false);
    assert.equal(getElementById('pos-btn-confirm').textContent, 'Xác nhận bán hàng');
    assert.doesNotMatch(getElementById('pos-draft-status').textContent, /thử lại|đang được khóa/i);
});
