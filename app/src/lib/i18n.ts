import { create } from "zustand";

// 界面语言。文字都写成 t("中文", "English")，两种写在一起，不会漏翻。
// Names in the game (species, moves, abilities, items…) come from the backend in the same language.

export type Lang = "zh" | "en";

const STORAGE_KEY = "pkhextra.lang";

/**
 * Start with the last language to avoid a flash; after that the backend's value wins (applySettings in the store).
 * navigator.language is unreliable in macOS's WebView; use it only on first launch, before the backend has answered.
 */
function initialLang(): Lang {
  try {
    const saved = localStorage.getItem(STORAGE_KEY);
    if (saved === "zh" || saved === "en") return saved;
  } catch {
    // If it can't be read, follow the system language
  }
  return navigator.language.toLowerCase().startsWith("zh") ? "zh" : "en";
}

export const useLangStore = create<{ lang: Lang }>(() => ({ lang: initialLang() }));

document.documentElement.lang = useLangStore.getState().lang === "en" ? "en" : "zh-CN";

export const getLang = (): Lang => useLangStore.getState().lang;

/** Picks a sentence by the current language. In components use useT() so they re-render when the language switches. */
export function t(zh: string, en: string): string {
  return getLang() === "en" ? en : zh;
}

/** For components: subscribes to the language and returns t. */
export function useT(): typeof t {
  useLangStore((s) => s.lang);
  return t;
}

export function useLang(): Lang {
  return useLangStore((s) => s.lang);
}

/** Changes only the UI side (the backend's language is changed together by setLanguage in the store). */
export function applyLang(lang: Lang) {
  try {
    localStorage.setItem(STORAGE_KEY, lang);
  } catch {
    // Not being able to remember doesn't matter; the backend settings have it too
  }
  document.documentElement.lang = lang === "en" ? "en" : "zh-CN";
  useLangStore.setState({ lang });
}

/** Format numbers with thousands separators by language. */
export const fmt = (n: number) => n.toLocaleString(getLang() === "en" ? "en-US" : "zh-CN");
