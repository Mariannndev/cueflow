'use strict';
// "Listen together": a panel by the dock. The host opens a room and copies its link; a friend pastes it and joins.
// The app does the rest: the room only tells what plays, and each guest plays it from their own account.

Object.assign(Words.uk, {
  together: 'Слухати разом', togetherOpen: 'Створити кімнату', togetherJoin: 'Зайти', togetherLinkHint: 'Посилання від друга',
  togetherOr: 'або зайдіть до друга', togetherCopy: 'Копіювати посилання', togetherClose: 'Закрити кімнату', togetherLeave: 'Вийти з кімнати',
  togetherGuests: (n) => (n === 0 ? 'Поки що нікого' : `У кімнаті: ${n}`), togetherAddress: 'Адреса',
  togetherAbout: 'Кожен слухає зі свого акаунта, а кімната передає лише, що грає, де саме і чи на паузі.',
  togetherWarn: 'У посиланні ваша IP-адреса: давайте його лише тим, кого знаєте. Працює в одній мережі (Wi-Fi). Через інтернет потрібен проброс порту або VPN. Windows може спитати дозвіл для мережі.',
  togetherHost: 'Ви ведете кімнату', togetherGuest: 'Ви в кімнаті',
});
Object.assign(Words.en, {
  together: 'Listen together', togetherOpen: 'Open a room', togetherJoin: 'Join', togetherLinkHint: 'A link from a friend',
  togetherOr: 'or join a friend', togetherCopy: 'Copy the link', togetherClose: 'Close the room', togetherLeave: 'Leave the room',
  togetherGuests: (n) => (n === 0 ? 'Nobody yet' : `In the room: ${n}`), togetherAddress: 'Address',
  togetherAbout: 'Everyone listens from their own account; the room only passes on what plays, where in it, and whether it is paused.',
  togetherWarn: 'The link holds your IP address: give it only to people you know. It works on one network (Wi-Fi). Over the internet it needs port forwarding or a VPN. Windows may ask to allow network access.',
  togetherHost: 'You host a room', togetherGuest: 'You are in a room',
});

const Together = (() => {
  const box = el('div');
  box.id = 'together';
  box.setAttribute('role', 'dialog');
  box.hidden = true;
  $('#sleep').after(box);
  const btn = el('button', 'icon');
  btn.dataset.act = 'together';
  btn.setAttribute('aria-haspopup', 'dialog');
  btn.setAttribute('aria-expanded', 'false');
  btn.append(icon('i-users'));
  $('[data-act=history]').before(btn);
  let S = { role: null };

  function draw() {
    const parts = [el('h3', '', W.together)];
    if (S.role === 'host') {
      parts.push(el('p', 'role', W.togetherHost));
      const link = el('input', 'link');
      link.readOnly = true;
      link.value = S.link || '';
      link.onfocus = () => link.select();
      label(link, W.togetherCopy);
      const copy = el('button', 'icon');
      copy.type = 'button';
      copy.append(icon('i-copy'));
      label(copy, W.togetherCopy);
      copy.onclick = () => post({ cmd: 'together', op: 'copy' });
      const row = el('div', 'linkrow');
      row.append(link, copy);
      parts.push(row);
      if (S.addresses?.length > 1) {
        const s = el('select');
        for (const a of S.addresses) { const o = el('option', '', a); o.value = a; s.append(o); }
        s.value = S.address;
        s.onchange = () => post({ cmd: 'together', op: 'address', address: s.value });
        const f = el('label', 'field');
        f.append(el('span', '', W.togetherAddress), s);
        parts.push(f);
      }
      parts.push(el('p', 'note', W.togetherGuests(S.guests || 0)), el('p', 'warn', W.togetherWarn),
        pill(W.togetherClose, 'i-exit', () => post({ cmd: 'together', op: 'leave' })));
    } else if (S.role === 'guest') {
      parts.push(el('p', 'role', W.togetherGuest), el('p', 'note', S.status || ''),
        pill(W.togetherLeave, 'i-exit', () => post({ cmd: 'together', op: 'leave' })));
    } else {
      parts.push(el('p', 'about', W.togetherAbout), pill(W.togetherOpen, 'i-users', () => post({ cmd: 'together', op: 'open' })),
        el('p', 'or', W.togetherOr));
      const input = el('input', 'link');
      input.placeholder = 'cueflow-room://…';
      label(input, W.togetherLinkHint);
      input.maxLength = 300;
      const join = pill(W.togetherJoin, null, () => { if (input.value.trim()) post({ cmd: 'together', op: 'join', link: input.value.trim() }); });
      input.onkeydown = (e) => { if (e.key === 'Enter') join.click(); };
      input.oninput = () => { if (S.error) post({ cmd: 'together', op: 'clear' }); };
      const row = el('div', 'linkrow');
      row.append(input, join);
      parts.push(row);
      if (S.status) parts.push(el('p', 'note', S.status));
    }
    if (S.error) parts.push(el('p', 'error', S.error));
    const focused = box.contains(document.activeElement) && document.activeElement.classList.contains('link') ? document.activeElement.value : null;
    box.replaceChildren(...parts);
    // Typing a link survives a redraw (a status change while the guest types).
    if (focused !== null && !S.role) { const i = $('input.link', box); i.value = focused; i.focus(); }
  }

  function toggle(on = box.hidden) {
    if (on) { Look.close(); Fx.close(); Sleep.close(); draw(); }
    box.hidden = !on;
    btn.setAttribute('aria-expanded', on);
  }
  act.together = () => toggle();
  label(btn, W.together);
  addEventListener('pointerdown', (e) => { if (!box.hidden && !e.target.closest('#together, [data-act=together]') && e.target.isConnected) toggle(false); });
  addEventListener('keydown', (e) => { if (e.key === 'Escape' && !box.hidden) toggle(false); });
  document.addEventListener('stage-together', (e) => {
    S = e.detail;
    btn.classList.toggle('on', !!S.role);
    if (!box.hidden) draw();
  });
  return { toggle, get open() { return !box.hidden; } };
})();
