// Виджеты, которые полоса встраивает в страницу WealthyExile:
//  - YouTube-плеер в карточке Breakdown (справа от иконок валют);
//  - музыкальный плеер под правой кнопкой «Go premium».
// Скрипт ставится один раз на страницу (window.__exs), дальше полоса раз в ~0,7 с вызывает __exs.run(args):
// отдаёт состояние музыки и забирает нажатия кнопок. В JS только одинарные кавычки: строка C# дословная.

namespace ExileStrip
{
  static class Widgets
  {
    public const string Js = @"(() => {
if (window.__exsV !== 6) {
  window.__exsV = 6;
  ['exs-style', 'exs-yt', 'exs-mu'].forEach(id => { const e = document.getElementById(id); if (e) e.remove(); });
  const S = window.__exs = { cmds: [], thumbKey: '', lang: 'ru', st: null, stAt: 0, editing: false };
  const T = {
    ru: { paste: 'Ссылка на YouTube: видео или плейлист', go: 'Смотреть', change: 'Другое видео', nothing: 'Ничего не играет', hint: 'Включите музыку в любом плеере', bad: 'Не похоже на ссылку YouTube' },
    en: { paste: 'YouTube link: video or playlist', go: 'Watch', change: 'Other video', nothing: 'Nothing is playing', hint: 'Play music in any player', bad: 'Not a YouTube link' }
  };
  S.t = k => (T[S.lang] || T.ru)[k];
  const css = `
[data-exs-card] { position: relative !important; }
#exs-yt { position: absolute; right: 17px; top: 56px; width: 176px; height: 99px; z-index: 5; background: #000;
  border: 1px solid #5c4523; box-shadow: 0 0 0 1px #000, 0 0 10px rgba(0,0,0,.7); }
#exs-yt.side { position: relative; right: auto; top: auto; width: 100%; height: auto; aspect-ratio: 16 / 9; margin-top: 8px; box-sizing: border-box; }
#exs-yt { overflow: hidden; }
#exs-yt iframe { position: absolute; left: 0; top: 0; width: 100%; height: 100%; border: 0; display: block; }
#exs-yt .exs-yt-change { position: absolute; z-index: 2; top: 0; right: 0; width: 22px; height: 20px; padding: 0; opacity: 0; transition: opacity .15s;
  background: linear-gradient(180deg, #2c1f10, #0d0906); border: 1px solid #8a6a32; color: #f0d495; font: 12px/18px 'Palatino Linotype', serif; cursor: pointer; }
#exs-yt:hover .exs-yt-change { opacity: 1; }
.exs-yt-form { height: 100%; box-sizing: border-box; padding: 8px; display: flex; flex-direction: column; justify-content: center; gap: 6px;
  background: linear-gradient(180deg, #17100a, #0c0907); font-family: 'Palatino Linotype', serif; }
#exs-yt.side .exs-yt-form { padding: 5px 7px; gap: 4px; }
.exs-yt-form .exs-cap { font-size: 11px; color: #c8a050; font-variant: small-caps; letter-spacing: .04em; }
.exs-yt-form input { width: 100%; box-sizing: border-box; background: #0b0806; border: 1px solid #4a3920; color: #e0cfa6; padding: 4px 6px; font: 11px 'Palatino Linotype', serif; outline: none; }
.exs-yt-form input:focus { border-color: #c8a050; }
.exs-yt-form input.bad { border-color: #d06048; }
.exs-yt-form button, #exs-mu button { background: linear-gradient(180deg, #5a3f1a, #2a1c0c); border: 1px solid #8a6a32; color: #f3dfaa; cursor: pointer; }
.exs-yt-form button { font: bold 11px 'Palatino Linotype', serif; padding: 3px 0; }
.exs-yt-form button:hover, #exs-mu button:hover { filter: brightness(1.3); border-color: #c8a050; }
#exs-mu { margin-top: 8px; width: 100%; box-sizing: border-box; padding: 6px 8px 5px; font-family: 'Palatino Linotype', serif; color: #d8c7a0;
  background: linear-gradient(180deg, #17100a, #0c0907); border: 1px solid #4a3920; box-shadow: inset 0 1px 0 #6b5228, 0 0 0 1px #000; }
#exs-mu .exs-top { display: flex; gap: 7px; align-items: center; }
#exs-mu .exs-cover { width: 30px; height: 30px; flex: none; background: #0b0806 center / cover no-repeat; border: 1px solid #5c4523; }
#exs-mu .exs-cover.empty { background-image: radial-gradient(circle, #c8a050 0 2px, #3a2a14 3px 8px, #0b0806 9px) !important; }
#exs-mu .exs-meta { min-width: 0; flex: 1; }
#exs-mu .exs-title { font-size: 12px; font-weight: bold; color: #f0d495; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
#exs-mu .exs-artist { font-size: 11px; color: #a8946a; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
#exs-mu .exs-bar { margin-top: 6px; height: 5px; background: #2a1f12; border: 1px solid #4a3920; position: relative; }
#exs-mu .exs-bar.seek { cursor: pointer; }
#exs-mu .exs-bar.seek:hover { border-color: #c8a050; }
#exs-mu .exs-fill { height: 100%; width: 0; background: linear-gradient(90deg, #7a5a24, #e0b864); }
#exs-mu .exs-time { display: flex; justify-content: space-between; font-size: 10px; color: #8f7d58; margin-top: 2px; }
#exs-mu .exs-btns { display: flex; justify-content: center; gap: 6px; margin-top: 2px; }
#exs-mu .exs-btns button { width: 32px; height: 22px; padding: 0; display: grid; place-items: center; background: linear-gradient(180deg, #2c1f10, #0d0906); border-color: #5c4523; }
#exs-mu .exs-btns button[data-a=toggle] { width: 38px; border-color: #8a6a32; }
#exs-mu .exs-btns button.off { opacity: .35; pointer-events: none; }
#exs-mu .exs-btns svg { width: 14px; height: 14px; fill: #e0b864; }
`;
  S.style = () => {
    if (document.getElementById('exs-style')) return;
    const s = document.createElement('style'); s.id = 'exs-style'; s.textContent = css; document.head.appendChild(s);
  };

  // Ссылка YouTube -> { v: id видео, list: id плейлиста }.
  S.ytId = u => {
    u = (u || '').trim();
    if (!u) return null;
    if (/^[\w-]{11}$/.test(u)) return { v: u };
    try {
      const url = new URL(/^https?:/i.test(u) ? u : 'https://' + u);
      if (!/(^|\.)(youtube\.com|youtube-nocookie\.com|youtu\.be)$/i.test(url.hostname)) return null;
      const list = url.searchParams.get('list');
      let v = url.searchParams.get('v');
      if (!v) {
        const m = url.pathname.match(/\/(?:embed|shorts|live|v)\/([\w-]{11})/) || (/youtu\.be$/i.test(url.hostname) && url.pathname.match(/^\/([\w-]{11})/));
        if (m) v = m[1];
      }
      if (!v && !list) return null;
      return { v: v, list: list };
    } catch (e) { return null; }
  };

  S.renderYt = () => {
    const box = document.getElementById('exs-yt');
    if (!box) return;
    const saved = localStorage.getItem('exs-yt') || '';
    const id = S.ytId(saved);
    box.innerHTML = '';
    if (!id || S.editing) {
      const f = document.createElement('form'); f.className = 'exs-yt-form';
      const cap = document.createElement('div'); cap.className = 'exs-cap'; cap.textContent = 'YouTube';
      const i = document.createElement('input'); i.placeholder = S.t('paste'); i.value = saved; i.spellcheck = false;
      const b = document.createElement('button'); b.type = 'submit'; b.textContent = S.t('go');
      f.onsubmit = e => {
        e.preventDefault();
        if (S.ytId(i.value)) { localStorage.setItem('exs-yt', i.value.trim()); S.editing = false; S.renderYt(); }
        else { i.classList.add('bad'); i.title = S.t('bad'); }
      };
      f.append(cap, i, b);
      box.append(f);
      return;
    }
    const fr = document.createElement('iframe');
    let src = 'https://www.youtube-nocookie.com/embed/' + (id.v || 'videoseries') + '?rel=0&modestbranding=1&playsinline=1&iv_load_policy=3';
    if (id.list) src += '&list=' + encodeURIComponent(id.list);
    fr.src = src;
    fr.allow = 'autoplay; encrypted-media; picture-in-picture; fullscreen';
    fr.referrerPolicy = 'strict-origin-when-cross-origin';
    fr.allowFullscreen = true;
    const x = document.createElement('button'); x.className = 'exs-yt-change'; x.title = S.t('change'); x.textContent = '✎';
    x.onclick = () => { S.editing = true; S.renderYt(); };
    box.append(fr, x);
  };

  // Кнопка «Go premium» в боковой колонке: right — правая, иначе левая.
  S.premium = right => [...document.querySelectorAll('a, button')]
    .filter(e => /^\s*Go premium\s*$/i.test(e.textContent) && e.closest('.mantine-Stack-root'))
    .map(e => [e, e.getBoundingClientRect()])
    .filter(p => p[1].width > 0 && (right ? p[1].x > innerWidth / 2 : p[1].x < innerWidth / 2))
    .sort((p, q) => right ? q[1].x - p[1].x : p[1].x - q[1].x).map(p => p[0])[0];

  // Место для YouTube: справа от иконок в Breakdown, если там хватает ширины (иконки идут столбцами,
  // и их число зависит от стеша), иначе в левой колонке под «Go premium».
  S.yt = on => {
    let box = document.getElementById('exs-yt');
    const drop = () => { if (box) box.remove(); document.querySelectorAll('[data-exs-card]').forEach(c => c.removeAttribute('data-exs-card')); };
    if (!on) { drop(); return; }
    const h = [...document.querySelectorAll('.mantine-Title-root')].find(e => /^\s*Breakdown\s*$/i.test(e.textContent));
    const card = h && h.closest('.mantine-Card-root, .mantine-Paper-root');
    let avail = 0;
    if (card) {
      const cr = card.getBoundingClientRect();
      let right = cr.left + 17;
      card.querySelectorAll('.mantine-UnstyledButton-root').forEach(e => {
        if (box && box.contains(e)) return;
        const r = e.getBoundingClientRect();
        if (r.width && r.top > cr.top + 40) right = Math.max(right, r.right);
      });
      avail = Math.floor(cr.right - 17 - right - 14);
    }
    const inCard = box && card && box.parentElement === card;
    // Запас, чтобы плеер не прыгал туда-сюда при мелких сдвигах вёрстки.
    if (card && avail >= (inCard ? 110 : 130)) {
      const w = Math.min(176, avail), hh = Math.round(Math.min(99, w * 9 / 16));
      if (!inCard) { drop(); card.setAttribute('data-exs-card', '1'); box = document.createElement('div'); box.id = 'exs-yt'; card.appendChild(box); S.renderYt(); }
      box.style.width = w + 'px'; box.style.height = hh + 'px';
      return;
    }
    const a = S.premium(false);
    if (!a) { drop(); return; }
    if (box && box.classList.contains('side') && box.previousElementSibling === a) return;
    drop();
    box = document.createElement('div'); box.id = 'exs-yt'; box.className = 'side';
    a.after(box);
    S.renderYt();
  };

  const icon = {
    prev: '<svg viewBox=\'0 0 24 24\'><path d=\'M6 6h2v12H6zM9.5 12 18 6v12z\'/></svg>',
    next: '<svg viewBox=\'0 0 24 24\'><path d=\'M16 6h2v12h-2zM6 18V6l8.5 6z\'/></svg>',
    play: '<svg viewBox=\'0 0 24 24\'><path d=\'M8 5v14l11-7z\'/></svg>',
    pause: '<svg viewBox=\'0 0 24 24\'><path d=\'M6 5h4v14H6zm8 0h4v14h-4z\'/></svg>'
  };
  const fmt = s => { s = Math.max(0, Math.floor(s || 0)); const h = Math.floor(s / 3600), m = Math.floor(s / 60) % 60, x = s % 60;
    return (h ? h + ':' + String(m).padStart(2, '0') : m) + ':' + String(x).padStart(2, '0'); };

  S.buildMusic = () => {
    const b = document.createElement('div'); b.id = 'exs-mu';
    b.innerHTML = '<div class=\'exs-top\'><div class=\'exs-cover empty\'></div><div class=\'exs-meta\'><div class=\'exs-title\'></div><div class=\'exs-artist\'></div></div></div>'
      + '<div class=\'exs-bar\'><div class=\'exs-fill\'></div></div><div class=\'exs-time\'><span class=\'exs-pos\'></span><span class=\'exs-dur\'></span></div>'
      + '<div class=\'exs-btns\'><button data-a=\'prev\'>' + icon.prev + '</button><button data-a=\'toggle\'>' + icon.play + '</button><button data-a=\'next\'>' + icon.next + '</button></div>';
    b.querySelectorAll('button').forEach(btn => btn.onclick = e => { e.preventDefault(); S.cmds.push({ a: btn.dataset.a }); });
    const bar = b.querySelector('.exs-bar');
    bar.onclick = e => {
      if (!bar.classList.contains('seek') || !S.st) return;
      const r = bar.getBoundingClientRect();
      const f = Math.max(0, Math.min(1, (e.clientX - r.left) / r.width));
      S.cmds.push({ a: 'seek', f: f });
      S.st.pos = f * S.st.dur; S.stAt = Date.now(); S.tickMusic();
    };
    S.thumbKey = '';
    return b;
  };

  // Время и полоса между обновлениями от полосы.
  S.tickMusic = () => {
    const b = document.getElementById('exs-mu'), st = S.st;
    if (!b || !st || st.none) return;
    let pos = st.pos || 0;
    if (st.playing) pos += (Date.now() - S.stAt) / 1000;
    if (st.dur > 0) pos = Math.min(pos, st.dur);
    b.querySelector('.exs-pos').textContent = st.dur > 0 ? fmt(pos) : '';
    b.querySelector('.exs-dur').textContent = st.dur > 0 ? fmt(st.dur) : '';
    b.querySelector('.exs-fill').style.width = st.dur > 0 ? (100 * pos / st.dur) + '%' : '0';
  };
  setInterval(() => S.tickMusic(), 250);

  S.music = (on, st) => {
    let box = document.getElementById('exs-mu');
    const a = on && S.premium(true);
    if (!a) { if (box) box.remove(); return; }
    if (!box || box.previousElementSibling !== a) { if (box) box.remove(); box = S.buildMusic(); a.after(box); }
    if (!st) return;
    S.st = st; S.stAt = Date.now();
    const title = box.querySelector('.exs-title'), artist = box.querySelector('.exs-artist'), cover = box.querySelector('.exs-cover');
    if (st.none) {
      title.textContent = S.t('nothing'); artist.textContent = S.t('hint');
      cover.classList.add('empty'); cover.style.backgroundImage = ''; S.thumbKey = '';
    } else {
      title.textContent = st.title || st.app || '—'; title.title = st.title || '';
      artist.textContent = st.artist || st.app || ''; artist.title = artist.textContent;
      if (st.thumb) { cover.style.backgroundImage = 'url(' + st.thumb + ')'; cover.classList.remove('empty'); S.thumbKey = st.thumbKey; }
      else if (!st.thumbKey) { cover.style.backgroundImage = ''; cover.classList.add('empty'); S.thumbKey = ''; }
    }
    const btns = box.querySelectorAll('button');
    btns[0].classList.toggle('off', !!st.none || !st.canPrev);
    btns[2].classList.toggle('off', !!st.none || !st.canNext);
    btns[1].classList.toggle('off', !!st.none);
    const want = st.playing ? 'pause' : 'play';
    if (btns[1].dataset.icon !== want) { btns[1].innerHTML = icon[want]; btns[1].dataset.icon = want; }
    box.querySelector('.exs-bar').classList.toggle('seek', !st.none && !!st.canSeek);
    if (st.none) { box.querySelector('.exs-pos').textContent = ''; box.querySelector('.exs-dur').textContent = ''; box.querySelector('.exs-fill').style.width = '0'; }
    S.tickMusic();
  };

  S.run = args => {
    if (args.lang !== S.lang) {
      S.lang = args.lang;
      ['exs-yt', 'exs-mu'].forEach(id => { const e = document.getElementById(id); if (e) e.remove(); });
    }
    S.style();
    S.yt(!!args.yt);
    S.music(!!args.mu, args.st);
    return JSON.stringify({ c: S.cmds.splice(0), k: S.thumbKey });
  };
}
return null;
})()";
  }
}
