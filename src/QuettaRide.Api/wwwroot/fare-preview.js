(() => {
  const form = document.querySelector('form[action="/admin/pricing"]');
  const preview = document.querySelector("#fare-preview");
  const value = name => Number((form.elements[name] || preview.querySelector('[name="'+name+'"]')).value);
  function calculate() {
    const hour = value("hour"), start = value("from"), end = value("to");
    const peak = form.elements.peak.checked && (start < end ? hour >= start && hour < end : hour >= start || hour < end);
    const meter = value("base") + value("distance") * (value("km") + value("fuel")) + value("duration") * value("minute");
    const fare = Math.ceil((Math.max(value("minimum"),meter*(peak?value("multiplier"):1))*(1+value("tax")/100))*100-1e-8)/100;
    preview.querySelector("output").textContent = "Estimated fare PKR " + fare.toFixed(2) + " · Commission PKR " + (fare*value("commission")/100).toFixed(2);
  }
  document.addEventListener("input",calculate);
  calculate();
})();
