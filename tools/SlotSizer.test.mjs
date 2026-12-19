// Run with node --test tools/SlotSizer.test.mjs. No browser or NuGet packages needed.
import { test } from "node:test";
import assert from "node:assert/strict";
import { observe, disconnect } from "../Shared.Blazor.Components/Layout/SlotSizer.razor.js";

test("only changes in usable capacity cross the Blazor boundary", () => {
    const observers = [];
    globalThis.ResizeObserver = globalThis.MutationObserver = class {
        constructor(callback) { this.notify = callback; observers.push(this); }
        observe() {}
        disconnect() { this.stopped = true; }
    };
    globalThis.getComputedStyle = () => ({ columnGap: "5px" });
    const box = width => ({ width, getBoundingClientRect() { return this; } });
    const container = { ...box(500), dataset: {}, isConnected: true };
    const reserved = box(135); // Previous (80), one gap (5), Next (50).
    const sample = box(40);
    const counts = [];
    const receiver = {
        invokeMethodAsync(method, slots) {
            assert.equal(method, "SetSlots");
            counts.push(slots);
            return Promise.resolve();
        }
    };

    observe(container, reserved, sample, receiver);
    const [resize, limitChange] = observers;
    for (const width of [500, 499, 495, 494, 493, 495]) {
        container.width = width;
        resize.notify();
    }
    assert.deepEqual(counts, [8, 7, 8]);

    container.dataset.limit = "3";
    limitChange.notify();
    container.width = 700;
    resize.notify();
    assert.deepEqual(counts, [8, 7, 8, 3]);

    container.width = 110;
    resize.notify();
    delete container.dataset.limit;
    reserved.width = 0;
    resize.notify();
    sample.width = 60;
    resize.notify();
    assert.deepEqual(counts, [8, 7, 8, 3, 0, 2, 1]);

    disconnect(container);
    assert.ok(observers.every(observer => observer.stopped));
});
