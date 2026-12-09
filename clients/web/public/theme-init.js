(function () {
  var root = document.documentElement;
  var dark = true;

  try {
    var stored = localStorage.getItem('sharpnote.theme');
    dark =
      stored === 'dark' ||
      (stored !== 'light' &&
        Boolean(globalThis.matchMedia?.('(prefers-color-scheme: dark)').matches));
    root.lang = localStorage.getItem('sharpnote.locale') === 'zh' ? 'zh' : 'en';
  } catch {
    dark = Boolean(globalThis.matchMedia?.('(prefers-color-scheme: dark)').matches);
  }

  root.style.colorScheme = dark ? 'dark' : 'light';
  root.dataset.theme = dark ? 'dark' : 'light';
})();
