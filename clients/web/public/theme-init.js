(function () {
  var root = document.documentElement;

  try {
    var stored = localStorage.getItem('sharpnote.theme');
    if (stored === 'dark' || stored === 'light') {
      root.style.colorScheme = stored;
      root.dataset.theme = stored;
    }
    root.lang = localStorage.getItem('sharpnote.locale') === 'zh' ? 'zh' : 'en';
  } catch {
    // Follow CSS `color-scheme: light dark` natively when storage is unavailable.
  }
})();
