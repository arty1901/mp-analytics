// Development-only fake of window.Telegram.WebApp for local browser demos.
// Not part of the app bundle: copy to web/public/ and temporarily point
// web/src/index.html at it instead of https://telegram.org/js/telegram-web-app.js.
(() => {
  const params = new URLSearchParams(window.location.search);
  const requestedScheme = params.get('tgTheme') === 'dark' ? 'dark' : 'light';

  const lightTheme = {
    bg_color: '#ffffff',
    secondary_bg_color: '#f1f1f1',
    text_color: '#111111',
    hint_color: '#707579',
    link_color: '#2f7cf6',
    button_color: '#2f7cf6',
    button_text_color: '#ffffff',
    header_bg_color: '#ffffff',
    accent_text_color: '#2f7cf6',
    section_bg_color: '#ffffff',
    section_header_text_color: '#707579',
    subtitle_text_color: '#707579',
    destructive_text_color: '#d93025',
    bottom_bar_bg_color: '#ffffff',
  };
  const darkTheme = {
    bg_color: '#17212b',
    secondary_bg_color: '#232e3c',
    text_color: '#f5f5f5',
    hint_color: '#aaaaaa',
    link_color: '#64b5ef',
    button_color: '#5288c1',
    button_text_color: '#ffffff',
    header_bg_color: '#17212b',
    accent_text_color: '#64b5ef',
    section_bg_color: '#232e3c',
    section_header_text_color: '#7f91a4',
    subtitle_text_color: '#aaaaaa',
    destructive_text_color: '#ef5b5b',
    bottom_bar_bg_color: '#17212b',
  };

  let themeParams = requestedScheme === 'dark' ? darkTheme : lightTheme;
  let backHandler = null;
  const handlers = {};

  const backButton = {
    show() {
      window.__telegramBackShown = true;
    },
    hide() {
      window.__telegramBackShown = false;
    },
    onClick(handler) {
      backHandler = handler;
      window.__telegramBackHandler = handler;
    },
    offClick(handler) {
      if (backHandler === handler) {
        backHandler = null;
        window.__telegramBackHandler = null;
      }
    },
  };

  const startParam = params.get('tgStartParam');
  window.Telegram = {
    WebApp: {
      initData: params.get('tgInitData') ?? '',
      colorScheme: requestedScheme,
      themeParams,
      initDataUnsafe: startParam ? { start_param: startParam } : {},
      ready() {},
      expand() {},
      disableVerticalSwipes() {},
      setHeaderColor() {},
      setBackgroundColor() {},
      onEvent(name, handler) {
        (handlers[name] ??= []).push(handler);
      },
      offEvent(name, handler) {
        handlers[name] = (handlers[name] ?? []).filter((item) => item !== handler);
      },
      BackButton: backButton,
    },
  };

  window.__setTelegramTheme = (scheme, customTheme) => {
    const webApp = window.Telegram.WebApp;
    webApp.colorScheme = scheme === 'dark' ? 'dark' : 'light';
    if (customTheme) {
      themeParams = { ...themeParams, ...customTheme };
    } else {
      themeParams = webApp.colorScheme === 'dark' ? darkTheme : lightTheme;
    }
    webApp.themeParams = themeParams;
    for (const handler of handlers.themeChanged ?? []) {
      handler();
    }
  };
})();
