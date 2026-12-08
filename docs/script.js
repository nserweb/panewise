// Panewise demo: one screen, several virtual monitors. Layouts are fractions of the screen (x, y, width, height).
(function () {
  const layouts = {
    focus:   [[0, 0, .58, 1], [.58, 0, .42, .5], [.58, .5, .42, .5]],
    columns: [[.25, 0, .5, 1], [0, 0, .25, 1], [.75, 0, .25, 1]],
    grid:    [[0, 0, .5, .5], [.5, 0, .5, .5], [0, .5, .5, .5], [.5, .5, .5, .5]],
    split:   [[0, 0, .5, 1], [.5, 0, .5, 1]],
  };
  const order = Object.keys(layouts);

  const bodies = {
    code: () => ['k', '', 's', '', 'f', 'k', '', 's', '', '', 'f', ''].map((c, i) =>
      `<div class="ln ${c}" style="width:${[38, 64, 52, 80, 30, 46, 72, 58, 40, 66, 34, 54][i]}%;margin-left:${[0, 6, 6, 12, 12, 6, 0, 6, 12, 12, 6, 0][i]}%"></div>`).join(''),
    web: () => '<div class="hero-img"></div><div class="ln" style="width:60%"></div><div class="ln" style="width:85%"></div><div class="cols"><span></span><span></span><span></span></div>',
    chat: () => '<div class="bub"></div><div class="bub me"></div><div class="bub" style="width:48%"></div><div class="bub me" style="width:40%"></div><div class="bub"></div>',
    notes: () => '<div class="ln title"></div>' + [90, 75, 82, 60, 88, 70, 50].map(w => `<div class="ln" style="width:${w}%"></div>`).join(''),
  };
  const appColours = { code: '#49c6a3', web: '#ff8f5a', chat: '#5b7cff', notes: '#f2b866' };

  const screen = document.getElementById('screen');
  if (!screen) return;
  const zones = [...screen.querySelectorAll('.zone')];
  const buttons = [...document.querySelectorAll('.layout-picker button')];

  zones.forEach(zone => {
    const app = zone.dataset.app;
    zone.querySelector('.body').innerHTML = bodies[app]();
    const apps = Object.keys(appColours).map(a =>
      `<span class="a${a === app ? ' on' : ''}" style="background:${appColours[a]}"></span>`).join('');
    zone.querySelector('.tb').innerHTML = '<span class="s"><b></b><b></b><b></b><b></b></span>' + apps;
  });

  let current = 0;
  function show(name) {
    const rects = layouts[name];
    zones.forEach((zone, i) => {
      const r = rects[i] || rects[rects.length - 1];
      zone.style.left = r[0] * 100 + '%';
      zone.style.top = r[1] * 100 + '%';
      zone.style.width = r[2] * 100 + '%';
      zone.style.height = r[3] * 100 + '%';
      zone.classList.toggle('hidden', i >= rects.length);
    });
    buttons.forEach(b => b.setAttribute('aria-pressed', String(b.dataset.layout === name)));
    current = order.indexOf(name);
  }

  const reduced = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
  let timer = null;
  function start() {
    if (reduced || timer) return;
    timer = setInterval(() => show(order[(current + 1) % order.length]), 3600);
  }
  function stop() { clearInterval(timer); timer = null; }

  buttons.forEach(b => b.addEventListener('click', () => { stop(); show(b.dataset.layout); }));
  screen.addEventListener('mouseenter', stop);
  screen.addEventListener('mouseleave', () => { if (!document.querySelector('.layout-picker button:focus')) start(); });
  document.addEventListener('visibilitychange', () => (document.hidden ? stop() : start()));

  show('focus');
  start();
})();
