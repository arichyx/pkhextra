import { useEffect, useState } from "react";
import { open as openDialog } from "@tauri-apps/plugin-dialog";
import { ArrowRightIcon, ClockIcon, FolderOpenIcon, Gamepad2Icon, SettingsIcon, UserIcon } from "lucide-react";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Kbd } from "@/components/ui/kbd";
import { Skeleton } from "@/components/ui/skeleton";
import { BrandMark } from "@/components/brand";
import { type SaveListItem, rpc } from "@/lib/api";
import { findEmulatorSaves } from "@/lib/emulator";
import { t, useLang, useT } from "@/lib/i18n";
import { devUpdateBackend, fail, openSave, useApp } from "@/lib/store";

export async function pickAndOpen() {
  const path = await openDialog({ multiple: false, directory: false, title: t("打开存档", "Open Save File") });
  if (typeof path === "string") await openSave(path);
}

/** The short game name in the square: Chinese takes the first two characters; English takes the capital letters and digits (HeartGold → HG), or the first three letters if there aren't enough. */
const shortGame = (g: string) => {
  if (g.length <= 3) return g;
  if (/[\u4e00-\u9fff]/.test(g)) return g.slice(0, 2);
  const caps = g.replace(/[^A-Z0-9]/g, "");
  return caps.length >= 2 ? caps.slice(0, 3) : g.slice(0, 3);
};

function SaveRow({ s }: { s: SaveListItem }) {
  const t = useT();
  return (
    <button
      type="button"
      onClick={() => void openSave(s.path)}
      title={s.path}
      className="surface group flex items-center gap-4 rounded-2xl px-4 py-3.5 text-left transition-[background,transform] hover:-translate-y-px hover:bg-white/5"
    >
      <div className="flex size-12 shrink-0 items-center justify-center rounded-xl bg-gradient-to-br from-primary/30 to-violet-500/20 text-sm font-semibold text-foreground shadow-[inset_0_1px_0_rgb(255_255_255/0.15)]">
        {s.game ? shortGame(s.game) : <Gamepad2Icon className="size-5" />}
      </div>
      <div className="flex min-w-0 flex-1 flex-col gap-1">
        <span className="flex min-w-0 items-center gap-2">
          <span className="truncate font-medium">{s.name}</span>
          {s.emulator && (
            <Badge variant="secondary" className="shrink-0 rounded-md px-1.5 text-[10px] font-normal text-muted-foreground">
              {s.emulator}
            </Badge>
          )}
        </span>
        <span className="flex items-center gap-3 text-xs text-muted-foreground">
          {s.trainer && (
            <span className="flex items-center gap-1">
              <UserIcon className="size-3" />
              {s.trainer}
            </span>
          )}
          {s.time && (
            <span className="tabular flex items-center gap-1">
              <ClockIcon className="size-3" />
              {s.time}
            </span>
          )}
          <span className="tabular">{t(`修改于 ${s.modified}`, `Modified ${s.modified}`)}</span>
        </span>
      </div>
      <ArrowRightIcon className="size-4 text-muted-foreground transition-transform group-hover:translate-x-0.5 group-hover:text-foreground" />
    </button>
  );
}

function SaveSection({ title, hint, saves }: { title: string; hint?: string; saves: SaveListItem[] }) {
  return (
    <section className="flex flex-col gap-3">
      <div className="flex items-baseline justify-between">
        <h2 className="text-sm font-semibold text-foreground/90">{title}</h2>
        {hint && <span className="text-xs text-muted-foreground">{hint}</span>}
      </div>
      <div className="flex flex-col gap-2">
        {saves.map((s) => (
          <SaveRow key={s.path} s={s} />
        ))}
      </div>
    </section>
  );
}

export function WelcomeView() {
  const t = useT();
  const lang = useLang();
  const [saves, setSaves] = useState<SaveListItem[] | null>(null);

  useEffect(() => {
    void (async () => {
      await devUpdateBackend(); // Dev build: switch to the new backend first
      try {
        // Saves the known emulators have used come from the Rust layer; the backend reads them and merges them with the recent ones.
        const found = await findEmulatorSaves().catch(() => []);
        setSaves(await rpc<SaveListItem[]>("listSaves", { found }));
      } catch (e) {
        fail(e);
        setSaves([]);
      }
    })();
  }, [lang]); // Game names come in the current language; refetch when it switches

  const recent = saves?.filter((s) => s.recent) ?? [];
  const found = saves?.filter((s) => !s.recent) ?? [];

  return (
    <div className="relative flex h-full flex-col overflow-y-auto">
      <div data-tauri-drag-region className="h-14 shrink-0" />
      <div className="mx-auto flex w-full max-w-3xl flex-1 flex-col gap-10 px-8 pt-6 pb-12">
        <header className="flex items-center gap-5">
          <BrandMark size={72} className="drop-shadow-[0_14px_30px_rgb(240_80_110/0.35)]" />
          <div className="flex flex-col gap-1">
            <h1 className="text-3xl font-semibold tracking-tight">PKHeXtra</h1>
            <p className="text-muted-foreground">{t("宝可梦存档编辑器 · 基于 PKHeX.Core", "Pokémon save editor · Built on PKHeX.Core")}</p>
          </div>
        </header>

        {saves === null ? (
          <div className="flex flex-col gap-2">
            <Skeleton className="h-20 rounded-2xl" />
            <Skeleton className="h-20 rounded-2xl" />
          </div>
        ) : saves.length === 0 ? (
          <div className="surface rounded-2xl px-5 py-8 text-center text-sm text-muted-foreground">
            {t(
              "还没找到存档。用下面的按钮打开一个存档文件，或者把文件拖进窗口。",
              "No saves found yet. Use the button below to open a save file, or drag one into the window.",
            )}
          </div>
        ) : (
          <>
            {recent.length > 0 && <SaveSection title={t("最近打开", "Recent")} saves={recent} />}
            {found.length > 0 && (
              <SaveSection
                title={t("在这台 Mac 上找到的存档", "Found on this Mac")}
                hint={t("DeSmuME 的存档目录 · mGBA 最近玩过的游戏", "DeSmuME's save folder · mGBA's recent games")}
                saves={found}
              />
            )}
          </>
        )}

        <section className="flex items-center gap-3">
          <Button onClick={() => void pickAndOpen()}>
            <FolderOpenIcon data-icon="inline-start" />
            {t("打开其他存档…", "Open Another Save…")}
            <Kbd className="ml-1 bg-black/15 text-primary-foreground/80">⌘O</Kbd>
          </Button>
          <Button variant="ghost" onClick={() => useApp.setState({ settingsOpen: true })}>
            <SettingsIcon data-icon="inline-start" />
            {t("设置", "Settings")}
          </Button>
          <span className="ml-auto text-xs text-muted-foreground">{t("也可以把存档文件直接拖进窗口", "You can also drop a save file onto the window")}</span>
        </section>
      </div>
    </div>
  );
}
