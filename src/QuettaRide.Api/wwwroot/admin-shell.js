(() => {
  const root = document.documentElement;
  const toggle = document.querySelector('#rail-toggle');
  const rail = document.querySelector('#ops-rail');
  const accountToggle = document.querySelector('#account-toggle');
  const accountPanel = document.querySelector('#account-panel');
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
    const choice = value === 'dark' || value === 'navy' ? 'dark' : 'white';
    root.dataset.opsTheme = choice;
    for (const button of document.querySelectorAll('[data-choice]'))
      button.setAttribute('aria-pressed', String(button.dataset.choice === choice));
  }
  function setAccount(open) {
    if (!accountPanel) return;
    accountPanel.hidden = !open;
    accountToggle.setAttribute('aria-expanded', String(open));
  }
  function typeSize(value) {
    const choice = value === 's' || value === 'l' ? value : 'm';
    root.dataset.type = choice;
    for (const button of document.querySelectorAll('[data-size]'))
      button.setAttribute('aria-pressed', String(button.dataset.size === choice));
  }
  theme(read('theme'));
  typeSize(read('type') || 'm');
  layout();
  toggle.addEventListener('click', () => {
    showRail(rail.hidden);
    if (!narrow.matches) save('rail', rail.hidden ? 'closed' : 'open');
  });
  narrow.addEventListener('change', layout);
  for (const button of document.querySelectorAll('[data-choice]'))
    button.addEventListener('click', () => { theme(button.dataset.choice); save('theme', button.dataset.choice); });
  for (const button of document.querySelectorAll('[data-size]'))
    button.addEventListener('click', () => { typeSize(button.dataset.size); save('type', button.dataset.size); });
  accountToggle?.addEventListener('click', event => {
    event.stopPropagation();
    setAccount(accountPanel.hidden);
  });
  document.addEventListener('click', event => {
    if (!accountPanel || accountPanel.hidden) return;
    if (accountPanel.contains(event.target) || accountToggle.contains(event.target)) return;
    setAccount(false);
  });
  document.addEventListener('keydown', event => {
    if (event.key !== 'Escape') return;
    if (accountPanel && !accountPanel.hidden) { setAccount(false); accountToggle.focus(); return; }
    if (narrow.matches && !rail.hidden) { showRail(false); toggle.focus(); }
  });
})();
