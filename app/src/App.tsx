import { useEffect, useState } from "react";
import { listen } from "@tauri-apps/api/event";
import { getCurrentWebview } from "@tauri-apps/api/webview";
import { save as saveDialog } from "@tauri-apps/plugin-dialog";
import { revealItemInDir } from "@tauri-apps/plugin-opener";
import {
  BackpackIcon,
  BoxesIcon,
  ChevronDownIcon,
  FileDownIcon,
  FolderOpenIcon,
  FolderSearchIcon,
  IdCardIcon,
  MonitorPlayIcon,
  RefreshCwIcon,
  SaveIcon,
  SettingsIcon,
  TriangleAlertIcon,
  XIcon,
} from "lucide-react";
import { Alert, AlertDescription, AlertTitle } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuGroup,
  DropdownMenuItem,
  DropdownMenuSeparator,
  DropdownMenuShortcut,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import { Kbd } from "@/components/ui/kbd";
import { Toaster } from "@/components/ui/sonner";
import { TooltipProvider } from "@/components/ui/tooltip";
import { BrandMark } from "@/components/brand";
import { BagView } from "@/views/bag-view";
import { DeleteDialog, DiscardDialog, QuitDialog, RomAbilityDialog, RomEditsDialog, SaveConfirmDialog, SettingsDialog } from "@/views/dialogs";
import { PokemonEditor } from "@/views/pokemon-editor";
import { StoragePanel } from "@/views/storage-panel";
import { TrainerView } from "@/views/trainer-view";
import { WelcomeView, pickAndOpen } from "@/views/welcome-view";
import {
  closeSave,
  devUpdateBackend,
  guardDirty,
  importPokemon,
  loadSettings,
  openSave,
  pollEmulator,
  reloadSave,
  restoreSession,
  save,
  setRom,
  useApp,
  type View,
} from "@/lib/store";
import { t, useT } from "@/lib/i18n";
import { cn } from "@/lib/utils";

const NAV: { id: View; icon: typeof BoxesIcon }[] = [
  { id: "pokemon", icon: BoxesIcon },
  { id: "bag", icon: BackpackIcon },
  { id: "trainer", icon: IdCardIcon },
];

const navText = (id: View) =>
  ({
    pokemon: { label: t("宝可梦", "Pokémon"), hint: t("队伍和盒子", "Party and boxes") },
    bag: { label: t("背包", "Bag"), hint: t("道具、树果、招式机", "Items, berries, TMs") },
    trainer: { label: t("训练家", "Trainer"), hint: t("名字、金钱、游戏时间", "Name, money, play time") },
  })[id];

async function saveAs() {
  const info = useApp.getState().info;
  if (!info) return;
  const path = await saveDialog({ defaultPath: info.fileName, title: t("另存为", "Save As") });
  if (path) await save({ path });
}

function Sidebar() {
  const info = useApp((s) => s.info)!;
  const view = useApp((s) => s.view);
  const dirty = useApp((s) => s.dirty);
  const emulator = useApp((s) => s.emulator);
  const t = useT();

  return (
    <aside className="relative flex w-60 shrink-0 flex-col border-r border-sidebar-border bg-sidebar/80 backdrop-blur-xl">
      <div data-tauri-drag-region className="flex h-[52px] shrink-0 items-center justify-end px-3">
        <BrandMark size={22} className="pointer-events-none opacity-90" />
      </div>

      <div className="mx-3 mb-4 flex flex-col gap-3 rounded-2xl bg-gradient-to-br from-primary/16 via-white/[0.03] to-violet-500/10 p-3.5 shadow-[inset_0_1px_0_rgb(255_255_255/0.08),inset_0_0_0_1px_rgb(255_255_255/0.06)]">
        <div className="flex items-center justify-between gap-2">
          <span className="truncate rounded-md bg-black/25 px-2 py-0.5 text-xs font-semibold" title={info.rom?.path}>
            {info.game}
          </span>
          <span className="shrink-0 text-[11px] text-muted-foreground">
            {info.rom ? t(`${info.baseGame}改版`, `${info.baseGame} hack`) : t(`第 ${info.generation} 世代`, `Gen ${info.generation}`)}
          </span>
        </div>
        <div className="flex flex-col gap-0.5">
          <span className="truncate text-[15px] font-semibold">{info.trainer}</span>
          <span className="tabular font-mono text-[11px] text-muted-foreground">ID {String(info.tid).padStart(5, "0")}</span>
        </div>
        <div className="flex items-center gap-1.5 text-[11px] text-muted-foreground" title={info.path}>
          <span className={cn("size-1.5 shrink-0 rounded-full", dirty ? "bg-warning shadow-[0_0_8px_var(--warning)]" : "bg-success/80")} />
          <span className="truncate">{dirty ? t("有修改未保存", "Unsaved changes") : info.fileName}</span>
        </div>
        {info.rom && (
          <button
            type="button"
            onClick={() => useApp.setState({ romEditsOpen: true })}
            className="-mt-1 self-start text-[11px] text-muted-foreground underline-offset-2 hover:text-foreground hover:underline"
          >
            {t("ROM 修改记录", "ROM edits")}
          </button>
        )}
      </div>

      <nav className="flex flex-col gap-0.5 px-3">
        {NAV.map((n) => (
          <button
            key={n.id}
            type="button"
            onClick={() => useApp.setState({ view: n.id })}
            className={cn(
              "group flex items-center gap-3 rounded-xl px-3 py-2 text-left transition-colors",
              view === n.id ? "bg-sidebar-accent text-sidebar-accent-foreground shadow-[inset_0_1px_0_rgb(255_255_255/0.05)]" : "text-sidebar-foreground/65 hover:bg-white/4 hover:text-sidebar-foreground",
            )}
          >
            <n.icon className={cn("size-[18px]", view === n.id && "text-primary")} />
            <span className="flex flex-col">
              <span className="text-sm font-medium">{navText(n.id).label}</span>
              <span className="text-[11px] text-muted-foreground">{navText(n.id).hint}</span>
            </span>
          </button>
        ))}
      </nav>

      <div className="mt-auto flex flex-col gap-1 p-3">
        <div className="mb-1 flex items-center gap-2 rounded-xl px-3 py-2 text-[11px] text-muted-foreground">
          <MonitorPlayIcon className="size-3.5" />
          {emulator?.playingThisSave ? (
            <span className="text-warning">
              {t(`${emulator.name ?? "模拟器"} 正在玩这个存档`, `${emulator.name ?? "An emulator"} is playing this save`)}
            </span>
          ) : emulator?.running ? (
            <span>{t(`${emulator.name ?? "模拟器"} 开着，没在玩这个存档`, `${emulator.name ?? "An emulator"} is open, not playing this save`)}</span>
          ) : (
            <span>{t("模拟器没在运行", "No emulator running")}</span>
          )}
        </div>
        <Button variant="ghost" size="sm" className="justify-start" onClick={() => useApp.setState({ settingsOpen: true })}>
          <SettingsIcon data-icon="inline-start" />
          {t("设置", "Settings")}
        </Button>
        <Button variant="ghost" size="sm" className="justify-start" onClick={() => void guardDirty(closeSave)}>
          <XIcon data-icon="inline-start" />
          {t("关闭存档", "Close Save")}
        </Button>
      </div>
    </aside>
  );
}

function Header() {
  const view = useApp((s) => s.view);
  const dirty = useApp((s) => s.dirty);
  const info = useApp((s) => s.info)!;
  const [saving, setSaving] = useState(false);
  const t = useT();
  const nav = navText(view);

  return (
    <header data-tauri-drag-region className="flex h-[68px] shrink-0 items-center gap-4 px-6">
      <div data-tauri-drag-region className="flex flex-1 flex-col">
        <h1 className="pointer-events-none text-xl font-semibold tracking-tight">{nav.label}</h1>
        <p className="pointer-events-none text-xs text-muted-foreground">{nav.hint}</p>
      </div>
      <div className="flex items-center">
        <Button
          className="rounded-r-none"
          disabled={saving}
          onClick={async () => {
            setSaving(true);
            await save();
            setSaving(false);
          }}
        >
          <SaveIcon data-icon="inline-start" />
          {t("保存", "Save")}
          <Kbd className="ml-1 bg-black/15 text-primary-foreground/80">⌘S</Kbd>
        </Button>
        <DropdownMenu>
          <DropdownMenuTrigger asChild>
            <Button className="rounded-l-none border-l border-black/15 px-2" aria-label={t("更多保存选项", "More save options")}>
              <ChevronDownIcon />
            </Button>
          </DropdownMenuTrigger>
          <DropdownMenuContent align="end" className="w-56">
            <DropdownMenuGroup>
              <DropdownMenuItem onSelect={() => void saveAs()}>
                <FileDownIcon />
                {t("另存为…", "Save As…")}
                <DropdownMenuShortcut>⇧⌘S</DropdownMenuShortcut>
              </DropdownMenuItem>
              <DropdownMenuItem onSelect={() => void guardDirty(reloadSave)}>
                <RefreshCwIcon />
                {dirty ? t("放弃修改，重新读取", "Discard Changes and Reload") : t("重新读取文件", "Reload File")}
              </DropdownMenuItem>
            </DropdownMenuGroup>
            <DropdownMenuSeparator />
            <DropdownMenuGroup>
              <DropdownMenuItem onSelect={() => void guardDirty(pickAndOpen)}>
                <FolderOpenIcon />
                {t("打开其他存档…", "Open Another Save…")}
                <DropdownMenuShortcut>⌘O</DropdownMenuShortcut>
              </DropdownMenuItem>
              <DropdownMenuItem onSelect={() => void revealItemInDir(info.path)}>
                <FolderSearchIcon />
                {t("在访达中显示存档", "Show Save in Finder")}
              </DropdownMenuItem>
            </DropdownMenuGroup>
          </DropdownMenuContent>
        </DropdownMenu>
      </div>
    </header>
  );
}

function EmulatorBanner() {
  const emulator = useApp((s) => s.emulator);
  const t = useT();
  if (!emulator?.playingThisSave) return null;
  const mgba = emulator.name === "mGBA";
  return (
    <div className="px-6 pb-3">
      <Alert className="border-warning/30 bg-warning/8">
        <TriangleAlertIcon className="text-warning" />
        <AlertTitle>{t(`${emulator.name ?? "模拟器"} 正在运行这个存档`, `${emulator.name ?? "An emulator"} is running this save`)}</AlertTitle>
        <AlertDescription>
          {mgba
            ? t(
                "可以先改，但保存前请在 mGBA 里关闭游戏（或退出 mGBA），不然游戏下次存档会把修改覆盖掉。改完重新打开游戏时，从游戏里的存档继续，不要读即时存档。",
                "You can edit now, but close the game in mGBA (or quit mGBA) before saving, or the game's next save will overwrite your changes. When you reopen the game, continue from the in-game save, not a save state.",
              )
            : t(
                "可以先改，但保存前请在模拟器里 “文件 → 关闭 ROM”（或退出模拟器），不然游戏下次存档会把修改覆盖掉。",
                "You can edit now, but choose File → Close ROM in the emulator (or quit it) before saving, or the game's next save will overwrite your changes.",
              )}
        </AlertDescription>
      </Alert>
    </div>
  );
}

/** Gen 3 hack but no ROM found: prompt to pick one. */
function RomBanner() {
  const needsRom = useApp((s) => s.info?.needsRom);
  const t = useT();
  if (!needsRom) return null;
  return (
    <div className="px-6 pb-3">
      <Alert className="border-primary/30 bg-primary/8">
        <TriangleAlertIcon className="text-primary" />
        <AlertTitle>{t("这个存档是改版游戏，需要对应的 ROM", "This save is from a ROM hack and needs its ROM")}</AlertTitle>
        <AlertDescription className="flex flex-wrap items-center gap-x-3 gap-y-2">
          <span>
            {t(
              "改版加了原版没有的宝可梦和招式，要读 ROM 里的数据才能正确显示和修改。也可以把 .gba 文件拖进窗口。",
              "The hack adds Pokémon and moves the original game doesn't have, so the ROM's data is needed to show and edit them. You can also drop the .gba file onto the window.",
            )}
          </span>
          <Button size="sm" onClick={() => void setRom()}>
            {t("选择 ROM 文件…", "Choose ROM File…")}
          </Button>
        </AlertDescription>
      </Alert>
    </div>
  );
}

function Workspace() {
  const view = useApp((s) => s.view);
  return (
    <div className="flex h-full">
      <Sidebar />
      <main className="flex min-w-0 flex-1 flex-col">
        <Header />
        <EmulatorBanner />
        <RomBanner />
        {view === "pokemon" && (
          <div className="flex min-h-0 flex-1">
            <StoragePanel />
            <PokemonEditor />
          </div>
        )}
        {view === "bag" && <BagView />}
        {view === "trainer" && <TrainerView />}
      </main>
    </div>
  );
}

function useGlobalEffects() {
  const hasSave = useApp((s) => !!s.info);
  const [dropping, setDropping] = useState(false);

  useEffect(() => {
    void loadSettings().then(restoreSession);
    const un = [
      listen("quit-requested", () => useApp.setState({ quitPrompt: true })),
      listen("sidecar-exit", () => {
        useApp.setState({ info: null, storage: null, detail: null, dirty: false });
      }),
      getCurrentWebview().onDragDropEvent((e) => {
        const p = e.payload;
        if (p.type === "enter" || p.type === "over") setDropping(true);
        else if (p.type === "leave") setDropping(false);
        else if (p.type === "drop") {
          setDropping(false);
          const path = p.paths[0];
          if (path) {
            if (/\.(p[kab]\d|[bcrx]k\d)$/i.test(path) && useApp.getState().info) {
              void importPokemon(path);
            } else if (/\.gba$/i.test(path) && useApp.getState().info?.generation === 3) {
              void setRom(path);
            } else {
              void guardDirty(() => openSave(path));
            }
          }
        }
      }),
    ];
    return () => un.forEach((p) => void p.then((f) => f()));
  }, []);

  // Check DeSmuME every 4 seconds
  useEffect(() => {
    if (!hasSave) return;
    const tick = () => {
      void pollEmulator();
      void devUpdateBackend();
    };
    tick();
    const timer = window.setInterval(tick, 4000);
    return () => window.clearInterval(timer);
  }, [hasSave]);

  // Keyboard shortcuts
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (!e.metaKey) return;
      const k = e.key.toLowerCase();
      if (k === "s") {
        e.preventDefault();
        if (!useApp.getState().info) return;
        (document.activeElement as HTMLElement | null)?.blur?.(); // first commit what is being typed
        window.setTimeout(() => void (e.shiftKey ? saveAs() : save()), 30);
      } else if (k === "o") {
        e.preventDefault();
        void guardDirty(pickAndOpen);
      } else if (k === ",") {
        e.preventDefault();
        useApp.setState({ settingsOpen: true });
      } else if (["1", "2", "3"].includes(k) && useApp.getState().info) {
        e.preventDefault();
        useApp.setState({ view: NAV[Number(k) - 1].id });
      }
    };
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, []);

  return dropping;
}

export default function App() {
  const hasSave = useApp((s) => !!s.info);
  const dropping = useGlobalEffects();
  const t = useT();

  return (
    <TooltipProvider delayDuration={400}>
      {hasSave ? <Workspace /> : <WelcomeView />}
      {dropping && (
        <div className="pointer-events-none fixed inset-3 z-40 flex items-center justify-center rounded-3xl border-2 border-dashed border-primary/60 bg-background/70 backdrop-blur-sm">
          <span className="text-lg font-medium">{t("松开就打开这个文件", "Drop to open this file")}</span>
        </div>
      )}
      <SaveConfirmDialog />
      <QuitDialog />
      <DeleteDialog />
      <RomAbilityDialog />
      <RomEditsDialog />
      <DiscardDialog />
      <SettingsDialog />
      <Toaster position="bottom-right" richColors closeButton />
    </TooltipProvider>
  );
}
