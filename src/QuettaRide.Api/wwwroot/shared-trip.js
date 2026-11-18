(() => {
  const token = location.hash.slice(1);
  const status = document.getElementById("status");
  const position = document.getElementById("position");
  const link = document.getElementById("map-link");
  const states = {Assigned: "Partner on the way", Arrived: "Partner at pickup", InProgress: "Trip in progress"};
  async function refresh() {
    link.hidden = true;
    position.textContent = "";
    if (!/^[\w-]{43}$/.test(token)) { status.textContent = "Trip link unavailable"; return; }
    try {
      const response = await fetch("/shared-trip/status", {method:"POST", credentials:"omit", cache:"no-store",
        headers:{"Content-Type":"application/json"},body:JSON.stringify({token})});
      if (response.status === 404) {status.textContent = "Trip sharing has ended or the link has expired."; return;}
      if (!response.ok) throw new Error();
      const trip = await response.json();
      status.textContent = states[trip.state] || "Trip update";
      if (trip.location) {
        const {lat,lng,observed} = trip.location;
        position.textContent = "Last location update · " + new Date(observed).toLocaleTimeString();
        link.href = "https://www.google.com/maps/search/?api=1&query="+encodeURIComponent(lat+","+lng);
        link.hidden = false;
      } else {position.textContent = "Waiting for a recent location update.";}
    } catch {status.textContent = "Could not refresh the trip. Retrying…";}
    setTimeout(refresh, 20000);
  }
  refresh();
})();
