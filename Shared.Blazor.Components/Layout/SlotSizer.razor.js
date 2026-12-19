const observers = new WeakMap();

export function observe(container, reserved, sample, receiver) {
    disconnect(container);
    let lastCount;

    function measure() {
        if (!container.isConnected) {
            disconnect(container);
            return;
        }
        const width = container.getBoundingClientRect().width;
        const fixed = reserved.getBoundingClientRect().width;
        const item = sample.getBoundingClientRect().width;
        const gap = parseFloat(getComputedStyle(container).columnGap) || 0;
        if (item <= 0) return;

        // The fixed group already includes its own gaps. With no fixed controls,
        // the last item needs no trailing gap.
        const usable = fixed > 0 ? width - fixed : width + gap;
        const capacity = Math.floor(usable / (item + gap));
        const limit = Number(container.dataset.limit ?? Infinity);
        const count = Math.max(0, Math.min(capacity, limit));
        if (count === lastCount) return;

        lastCount = count;
        receiver.invokeMethodAsync("SetSlots", count).catch(error => {
            if (observers.has(container) && container.isConnected) {
                lastCount = undefined;
                console.error("Could not report slot capacity.", error);
            }
        });
    }

    const sizes = new ResizeObserver(measure);
    sizes.observe(container);
    sizes.observe(reserved);
    sizes.observe(sample);
    const limits = new MutationObserver(measure);
    limits.observe(container, { attributes: true, attributeFilter: ["data-limit"] });
    observers.set(container, () => {
        sizes.disconnect();
        limits.disconnect();
    });
}

export function disconnect(container) {
    observers.get(container)?.();
    observers.delete(container);
}
