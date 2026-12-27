/* HireHub careers widget loader (Chunk 49a): <div data-hirehub-jobs="slug" data-limit data-theme data-accent> + this script. */
(function () {
  var s = document.currentScript || document.querySelector('script[src*="hirehub-jobs.js"]');
  if (!s || !s.src) return;
  var origin = new URL(s.src, location.href).origin, frames = [];
  function build(el) {
    var slug = el.getAttribute('data-hirehub-jobs') || '';
    if (el.getAttribute('data-hirehub-ready') || !/^[A-Za-z0-9_-]{1,64}$/.test(slug)) return;
    el.setAttribute('data-hirehub-ready', '1');
    var q = [], limit = el.getAttribute('data-limit'), theme = el.getAttribute('data-theme'), accent = el.getAttribute('data-accent');
    if (/^\d{1,3}$/.test(limit || '')) q.push('limit=' + limit);
    if (/^(light|dark|auto)$/.test(theme || '')) q.push('theme=' + theme);
    if (/^#?([0-9a-f]{3}|[0-9a-f]{6})$/i.test(accent || '')) q.push('accent=' + encodeURIComponent(accent));
    var f = document.createElement('iframe');
    f.src = origin + '/careers/' + slug + '/embed' + (q.length ? '?' + q.join('&') : '');
    f.title = 'Open positions';
    f.loading = 'lazy';
    f.scrolling = 'no';
    f.setAttribute('sandbox', 'allow-scripts allow-same-origin allow-popups allow-popups-to-escape-sandbox');
    f.style.cssText = 'width:100%;border:0;display:block;height:160px;color-scheme:normal';
    el.appendChild(f);
    frames.push(f);
  }
  window.addEventListener('message', function (e) {
    var d = e.data;
    if (e.origin !== origin || !d || d.type !== 'hirehub:height' || typeof d.height !== 'number' || !isFinite(d.height)) return;
    for (var i = 0; i < frames.length; i++)
      if (frames[i].contentWindow === e.source) frames[i].style.height = Math.min(Math.max(Math.ceil(d.height), 40), 5000) + 'px';
  });
  var els = document.querySelectorAll('[data-hirehub-jobs]');
  for (var i = 0; i < els.length; i++) build(els[i]);
})();
