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
import { cn } from "@/lib/utils";

const NAV: { id: View; label: string; icon: typeof BoxesIcon; hint: string }[] = [
  { id: "pokemon", label: "宝可梦", icon: BoxesIcon, hint: "队伍和盒子" },
  { id: "bag", label: "背包", icon: BackpackIcon, hint: "道具、树果、招式机" },
  { id: "trainer", label: "训练家", icon: IdCardIcon, hint: "名字、金钱、游戏时间" },
];

async function saveAs() {
  const info = useApp.getState().info;
  if (!info) return;
  const path = await saveDialog({ defaultPath: info.fileName, title: "另存为" });
  if (path) await save({ path });
}

function Sidebar() {
  const info = useApp((s) => s.info)!;
  const view = useApp((s) => s.view);
  const dirty = useApp((s) => s.dirty);
  const emulator = useApp((s) => s.emulator);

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
            {info.rom ? `${info.baseGame}改版` : `第 ${info.generation} 世代`}
          </span>
        </div>
        <div className="flex flex-col gap-0.5">
          <span className="truncate text-[15px] font-semibold">{info.trainer}</span>
          <span className="tabular font-mono text-[11px] text-muted-foreground">ID {String(info.tid).padStart(5, "0")}</span>
        </div>
        <div className="flex items-center gap-1.5 text-[11px] text-muted-foreground" title={info.path}>
          <span className={cn("size-1.5 shrink-0 rounded-full", dirty ? "bg-warning shadow-[0_0_8px_var(--warning)]" : "bg-success/80")} />
          <span className="truncate">{dirty ? "有修改未保存" : info.fileName}</span>
        </div>
        {info.rom && (
          <button
            type="button"
            onClick={() => useApp.setState({ romEditsOpen: true })}
            className="-mt-1 self-start text-[11px] text-muted-foreground underline-offset-2 hover:text-foreground hover:underline"
          >
            ROM 修改记录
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
              <span className="text-sm font-medium">{n.label}</span>
              <span className="text-[11px] text-muted-foreground">{n.hint}</span>
            </span>
          </button>
        ))}
      </nav>

      <div className="mt-auto flex flex-col gap-1 p-3">
        <div className="mb-1 flex items-center gap-2 rounded-xl px-3 py-2 text-[11px] text-muted-foreground">
          <MonitorPlayIcon className="size-3.5" />
          {emulator?.playingThisSave ? (
            <span className="text-warning">{emulator.name ?? "模拟器"} 正在玩这个存档</span>
          ) : emulator?.running ? (
            <span>{emulator.name ?? "模拟器"} 开着，没在玩这个存档</span>
          ) : (
            <span>模拟器没在运行</span>
          )}
        </div>
        <Button variant="ghost" size="sm" className="justify-start" onClick={() => useApp.setState({ settingsOpen: true })}>
          <SettingsIcon data-icon="inline-start" />
          设置
        </Button>
        <Button variant="ghost" size="sm" className="justify-start" onClick={() => void guardDirty(closeSave)}>
          <XIcon data-icon="inline-start" />
          关闭存档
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
  const nav = NAV.find((n) => n.id === view)!;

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
          保存
          <Kbd className="ml-1 bg-black/15 text-primary-foreground/80">⌘S</Kbd>
        </Button>
        <DropdownMenu>
          <DropdownMenuTrigger asChild>
            <Button className="rounded-l-none border-l border-black/15 px-2" aria-label="更多保存选项">
              <ChevronDownIcon />
            </Button>
          </DropdownMenuTrigger>
          <DropdownMenuContent align="end" className="w-56">
            <DropdownMenuGroup>
              <DropdownMenuItem onSelect={() => void saveAs()}>
                <FileDownIcon />
                另存为…
                <DropdownMenuShortcut>⇧⌘S</DropdownMenuShortcut>
              </DropdownMenuItem>
              <DropdownMenuItem onSelect={() => void guardDirty(reloadSave)}>
                <RefreshCwIcon />
                {dirty ? "放弃修改，重新读取" : "重新读取文件"}
              </DropdownMenuItem>
            </DropdownMenuGroup>
            <DropdownMenuSeparator />
            <DropdownMenuGroup>
              <DropdownMenuItem onSelect={() => void guardDirty(pickAndOpen)}>
                <FolderOpenIcon />
                打开其他存档…
                <DropdownMenuShortcut>⌘O</DropdownMenuShortcut>
              </DropdownMenuItem>
              <DropdownMenuItem onSelect={() => void revealItemInDir(info.path)}>
                <FolderSearchIcon />
                在访达中显示存档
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
  if (!emulator?.playingThisSave) return null;
  const mgba = emulator.name === "mGBA";
  return (
    <div className="px-6 pb-3">
      <Alert className="border-warning/30 bg-warning/8">
        <TriangleAlertIcon className="text-warning" />
        <AlertTitle>{emulator.name ?? "模拟器"} 正在运行这个存档</AlertTitle>
        <AlertDescription>
          {mgba
            ? "可以先改，但保存前请在 mGBA 里关闭游戏（或退出 mGBA），不然游戏下次存档会把修改覆盖掉。改完重新打开游戏时，从游戏里的存档继续，不要读即时存档。"
            : "可以先改，但保存前请在模拟器里 “文件 → 关闭 ROM”（或退出模拟器），不然游戏下次存档会把修改覆盖掉。"}
        </AlertDescription>
      </Alert>
    </div>
  );
}

/** 三代改版但没找到 ROM：提示去选。 */
function RomBanner() {
  const needsRom = useApp((s) => s.info?.needsRom);
  if (!needsRom) return null;
  return (
    <div className="px-6 pb-3">
      <Alert className="border-primary/30 bg-primary/8">
        <TriangleAlertIcon className="text-primary" />
        <AlertTitle>这个存档是改版游戏，需要对应的 ROM</AlertTitle>
        <AlertDescription className="flex flex-wrap items-center gap-x-3 gap-y-2">
          <span>改版加了原版没有的宝可梦和招式，要读 ROM 里的数据才能正确显示和修改。也可以把 .gba 文件拖进窗口。</span>
          <Button size="sm" onClick={() => void setRom()}>
            选择 ROM 文件…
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

  // 每 4 秒看一眼 DeSmuME
  useEffect(() => {
    if (!hasSave) return;
    const tick = () => {
      void pollEmulator();
      void devUpdateBackend();
    };
    tick();
    const t = window.setInterval(tick, 4000);
    return () => window.clearInterval(t);
  }, [hasSave]);

  // 快捷键
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (!e.metaKey) return;
      const k = e.key.toLowerCase();
      if (k === "s") {
        e.preventDefault();
        if (!useApp.getState().info) return;
        (document.activeElement as HTMLElement | null)?.blur?.(); // 先提交正在输入的内容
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

  return (
    <TooltipProvider delayDuration={400}>
      {hasSave ? <Workspace /> : <WelcomeView />}
      {dropping && (
        <div className="pointer-events-none fixed inset-3 z-40 flex items-center justify-center rounded-3xl border-2 border-dashed border-primary/60 bg-background/70 backdrop-blur-sm">
          <span className="text-lg font-medium">松开就打开这个文件</span>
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
