import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { runInNewContext } from 'node:vm';

const source = readFileSync(new URL('../../src/Pos.Web/wwwroot/js/pos-sales.js', import.meta.url), 'utf8');

test('cashier can save a cash draft before tender and must enter tender to confirm', async () => {
    const elements = new Map();
    const requests = [];
    function createElement() {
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
        if (!elements.has(id)) elements.set(id, createElement());
        return elements.get(id);
    }
    const app = getElementById('pos-sales-app');
    app.dataset = {
        canConfirm: 'true', canSave: 'true', currentShift: 'CA-001', requestId: 'req-001',
        saveUrl: '/BanHang/LuuNhap', confirmUrl: '/BanHang/XacNhanBan'
    };
    getElementById('pos-shift-open-toggle').checked = true;
    const product = createElement();
    product.dataset = { maHang: 'SP-SUA', tenHang: 'Sữa', dvt: 'Hộp', gia: '25000', ton: '10' };
    runInNewContext(source, {
        AbortController,
        document: { getElementById, createElement, querySelectorAll: selector => selector === '.pos-product-card' ? [product] : [] },
        window: { setTimeout: () => 1, clearTimeout() {}, addEventListener() {} },
        sessionStorage: { getItem: () => null, setItem() {}, removeItem() {} },
        fetch: async (url, options) => {
            requests.push({ url, data: JSON.parse(options.body) });
            return { status: 400, headers: { get: () => 'application/json' }, json: async () => ({ ok: false }) };
        }
    });

    product.handlers.click();
    await getElementById('pos-btn-confirm').handlers.click();
    assert.equal(requests.length, 0);
    assert.match(getElementById('pos-cash-given-error').textContent, /Tiền mặt khách đưa/);

    await getElementById('pos-btn-save-draft').handlers.click();
    assert.equal(requests.length, 1);
    assert.equal(requests[0].url, '/BanHang/LuuNhap');
    assert.equal(requests[0].data.tienKhachDua, null);
    assert.deepEqual(requests[0].data.dongBans, [{ maHang: 'SP-SUA', soLuong: 1 }]);
});
