import { useEffect, useState } from "react";
import { open as openDialog } from "@tauri-apps/plugin-dialog";
import { ArrowRightIcon, ClockIcon, FolderOpenIcon, Gamepad2Icon, SettingsIcon, UserIcon } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Kbd } from "@/components/ui/kbd";
import { Skeleton } from "@/components/ui/skeleton";
import { BrandMark } from "@/components/brand";
import { type SaveListItem, rpc } from "@/lib/api";
import { fail, openSave, useApp } from "@/lib/store";

export async function pickAndOpen() {
  const path = await openDialog({ multiple: false, directory: false, title: "打开存档" });
  if (typeof path === "string") await openSave(path);
}

export function WelcomeView() {
  const [saves, setSaves] = useState<SaveListItem[] | null>(null);

  useEffect(() => {
    rpc<SaveListItem[]>("listSaves").then(setSaves).catch((e) => {
      fail(e);
      setSaves([]);
    });
  }, []);

  return (
    <div className="relative flex h-full flex-col overflow-y-auto">
      <div data-tauri-drag-region className="h-14 shrink-0" />
      <div className="mx-auto flex w-full max-w-3xl flex-1 flex-col gap-10 px-8 pt-6 pb-12">
        <header className="flex items-center gap-5">
          <BrandMark size={72} className="drop-shadow-[0_14px_30px_rgb(240_80_110/0.35)]" />
          <div className="flex flex-col gap-1">
            <h1 className="text-3xl font-semibold tracking-tight">PKHeX Mac</h1>
            <p className="text-muted-foreground">DeSmuME 宝可梦存档编辑器 · 基于 PKHeX.Core</p>
          </div>
        </header>

        <section className="flex flex-col gap-3">
          <div className="flex items-baseline justify-between">
            <h2 className="text-sm font-semibold text-foreground/90">DeSmuME 里的存档</h2>
            <span className="text-xs text-muted-foreground">按最近修改排序</span>
          </div>
          {saves === null ? (
            <div className="flex flex-col gap-2">
              <Skeleton className="h-20 rounded-2xl" />
              <Skeleton className="h-20 rounded-2xl" />
            </div>
          ) : saves.length === 0 ? (
            <div className="surface rounded-2xl px-5 py-8 text-center text-sm text-muted-foreground">
              没在 DeSmuME 的存档目录里找到存档。可以用下面的按钮手动打开。
            </div>
          ) : (
            <div className="flex flex-col gap-2">
              {saves.map((s) => (
                <button
                  type="button"
                  key={s.path}
                  onClick={() => void openSave(s.path)}
                  className="surface group flex items-center gap-4 rounded-2xl px-4 py-3.5 text-left transition-[background,transform] hover:-translate-y-px hover:bg-white/5"
                >
                  <div className="flex size-12 shrink-0 items-center justify-center rounded-xl bg-gradient-to-br from-primary/30 to-violet-500/20 text-sm font-semibold text-foreground shadow-[inset_0_1px_0_rgb(255_255_255/0.15)]">
                    {s.game ?? <Gamepad2Icon className="size-5" />}
                  </div>
                  <div className="flex min-w-0 flex-1 flex-col gap-1">
                    <span className="truncate font-medium">{s.name}</span>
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
                      <span className="tabular">修改于 {s.modified}</span>
                    </span>
                  </div>
                  <ArrowRightIcon className="size-4 text-muted-foreground transition-transform group-hover:translate-x-0.5 group-hover:text-foreground" />
                </button>
              ))}
            </div>
          )}
        </section>

        <section className="flex items-center gap-3">
          <Button onClick={() => void pickAndOpen()}>
            <FolderOpenIcon data-icon="inline-start" />
            打开其他存档…
            <Kbd className="ml-1 bg-black/15 text-primary-foreground/80">⌘O</Kbd>
          </Button>
          <Button variant="ghost" onClick={() => useApp.setState({ settingsOpen: true })}>
            <SettingsIcon data-icon="inline-start" />
            设置
          </Button>
          <span className="ml-auto text-xs text-muted-foreground">也可以把存档文件直接拖进窗口</span>
        </section>
      </div>
    </div>
  );
}
