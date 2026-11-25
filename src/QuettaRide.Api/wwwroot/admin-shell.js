(() => {
  const root = document.documentElement;
  const toggle = document.querySelector('#rail-toggle');
  const rail = document.querySelector('#ops-rail');
  const narrow = matchMedia('(max-width: 760px)');
  function read(key) { try { return localStorage.getItem('qr.admin.' + key); } catch { return null; } }
  function save(key, value) { try { localStorage.setItem('qr.admin.' + key, value); } catch {} }
  function showRail(open) {
    rail.hidden = !open;
    root.classList.toggle('rail-closed', !open);
    toggle.setAttribute('aria-expanded', String(open));
  }
  function layout() { showRail(!narrow.matches && read('rail') !== 'closed'); }
  function theme(value) {
    root.dataset.opsTheme = value;
    for (const button of document.querySelectorAll('[data-choice]'))
      button.setAttribute('aria-pressed', String(button.dataset.choice === value));
  }
  theme(read('theme') === 'navy' ? 'navy' : 'white');
  layout();
  toggle.addEventListener('click', () => {
    showRail(rail.hidden);
    if (!narrow.matches) save('rail', rail.hidden ? 'closed' : 'open');
  });
  narrow.addEventListener('change', layout);
  for (const button of document.querySelectorAll('[data-choice]'))
    button.addEventListener('click', () => { theme(button.dataset.choice); save('theme', button.dataset.choice); });
  document.addEventListener('keydown', event => {
    if (event.key === 'Escape' && narrow.matches && !rail.hidden) { showRail(false); toggle.focus(); }
  });
})();
