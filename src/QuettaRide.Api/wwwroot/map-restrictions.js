(() => {
    if (new URLSearchParams(location.hash.slice(1)).has('editor')) return;
    let loading = false;
    async function refresh() {
        if (document.hidden || loading || !window.quettaZones) return;
        if (location.protocol === 'file:') {
            location.href = 'quettaride://zones';
            return;
        }
        loading = true;
        try {
            const response = await fetch('/api/map-restrictions',{cache:'no-store'});
            if(response.ok) window.quettaZones(await response.json());
        } catch { /* Keep the last received drawing while offline. */ }
        finally { loading = false; }
    }
    window.addEventListener('map-zones-ready',refresh);
    document.addEventListener('visibilitychange',refresh);
    refresh();
    setInterval(refresh,30000);
})();
