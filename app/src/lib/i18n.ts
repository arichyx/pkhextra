import { create } from "zustand";

// 界面语言。文字都写成 t("中文", "English")，两种写在一起，不会漏翻。
// 游戏里的名字（种类、招式、特性、道具……）由后台按同一个语言给出。

export type Lang = "zh" | "en";

const STORAGE_KEY = "pkhextra.lang";

/**
 * 启动时先用上次的语言，免得闪一下；之后以后台给的为准（store 里的 applySettings）。
 * navigator.language 在 macOS 的 WebView 里不可靠，只在第一次启动、后台还没回应时用一下。
 */
function initialLang(): Lang {
  try {
    const saved = localStorage.getItem(STORAGE_KEY);
    if (saved === "zh" || saved === "en") return saved;
  } catch {
    // 读不到就按系统语言
  }
  return navigator.language.toLowerCase().startsWith("zh") ? "zh" : "en";
}

export const useLangStore = create<{ lang: Lang }>(() => ({ lang: initialLang() }));

document.documentElement.lang = useLangStore.getState().lang === "en" ? "en" : "zh-CN";

export const getLang = (): Lang => useLangStore.getState().lang;

/** 按当前语言选一句。组件里用 useT()，这样切换语言时会重新渲染。 */
export function t(zh: string, en: string): string {
  return getLang() === "en" ? en : zh;
}

/** 组件里用：订阅语言，返回 t。 */
export function useT(): typeof t {
  useLangStore((s) => s.lang);
  return t;
}

export function useLang(): Lang {
  return useLangStore((s) => s.lang);
}

/** 只改界面这边（后台的语言由 store 里的 setLanguage 一起改）。 */
export function applyLang(lang: Lang) {
  try {
    localStorage.setItem(STORAGE_KEY, lang);
  } catch {
    // 记不住也没关系，后台设置里还有
  }
  document.documentElement.lang = lang === "en" ? "en" : "zh-CN";
  useLangStore.setState({ lang });
}

/** 数字按语言加千位分隔。 */
export const fmt = (n: number) => n.toLocaleString(getLang() === "en" ? "en-US" : "zh-CN");
