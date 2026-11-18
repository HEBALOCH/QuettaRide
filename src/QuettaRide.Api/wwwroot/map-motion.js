/* Map motion is visual only. The native callback always receives the selected coordinates. */
const mapMotion = (() => {
    const options = new URLSearchParams(location.hash.slice(1));
    const preference = matchMedia('(prefers-reduced-motion: reduce)');
    const enabled = () => options.get('motion') !== '0' && !preference.matches && !document.hidden;
    const entrance = options.get('intro') !== '0';
    function point(key) {
        const raw = ['Lat', 'Lng'].map(suffix => options.get(key + suffix));
        if (raw.some(value => value === null || value.trim() === '')) return null;
        const [lat, lng] = raw.map(Number);
        return valid(lat, lng) ? {lat, lng} : null;
    }
    function valid(lat, lng) {
        return Number.isFinite(lat) && Math.abs(lat) <= 90 && Number.isFinite(lng) && Math.abs(lng) <= 180;
    }
    function tween(duration, update) {
        if (!enabled()) { update(1); return; }
        const start = performance.now();
        function frame(now) {
            const t = enabled() ? Math.max(0, Math.min(1, (now - start) / duration)) : 1;
            update(1 - (1 - t) ** 3);
            if (t < 1) requestAnimationFrame(frame);
        }
        requestAnimationFrame(frame);
    }
    function rider(fix, update) {
        if (!fix) return;
        const prev = point('prior');
        if (!prev || options.has('stale') || !enabled()) { update(fix); return; }
        const dlat = fix.lat - prev.lat, dlng = fix.lng - prev.lng;
        const metres = 111320 * Math.hypot(dlat, dlng * Math.cos(fix.lat * Math.PI / 180));
        if (metres < 1 || metres > 1000) { update(fix); return; }
        update(prev);
        tween(650, p => update({lat:prev.lat + dlat * p, lng:prev.lng + dlng * p}));
    }
    return {options, enabled, entrance, valid, point, tween, rider};
})();
