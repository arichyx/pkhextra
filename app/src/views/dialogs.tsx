import { useEffect, useState } from "react";
import { invoke } from "@tauri-apps/api/core";
import { open as openDialog } from "@tauri-apps/plugin-dialog";
import { revealItemInDir } from "@tauri-apps/plugin-opener";
import { FolderOpenIcon, ImageIcon, XIcon } from "lucide-react";
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from "@/components/ui/alert-dialog";
import { Button } from "@/components/ui/button";
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from "@/components/ui/dialog";
import { Field, FieldDescription, FieldGroup, FieldLabel, FieldSeparator } from "@/components/ui/field";
import { NumberInput } from "@/components/number-input";
import { Empty, EmptyDescription, EmptyHeader, EmptyTitle } from "@/components/ui/empty";
import { rpc, type RomEdit } from "@/lib/api";
import { deletePokemon, fail, patchRomAbility, revertRomEdit, save, setKeepBackups, setSpriteRoot, useApp } from "@/lib/store";

/** DeSmuME 正在用这个存档运行游戏时，保存前确认一下。 */
export function SaveConfirmDialog() {
  const ask = useApp((s) => s.saveConfirm);
  const close = () => useApp.setState({ saveConfirm: null });
  return (
    <AlertDialog open={!!ask} onOpenChange={(o) => !o && close()}>
      <AlertDialogContent>
        <AlertDialogHeader>
          <AlertDialogTitle>游戏正在运行这个存档</AlertDialogTitle>
          <AlertDialogDescription>{ask?.message}</AlertDialogDescription>
        </AlertDialogHeader>
        <AlertDialogFooter>
          <AlertDialogCancel>先不保存</AlertDialogCancel>
          <AlertDialogAction
            variant="destructive"
            onClick={() => {
              const a = ask;
              close();
              if (a) void save({ path: a.path, force: true, thenQuit: a.thenQuit });
            }}
          >
            仍然保存
          </AlertDialogAction>
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  );
}

/** 关窗口 / ⌘Q 时还有没保存的修改。 */
export function QuitDialog() {
  const open = useApp((s) => s.quitPrompt);
  const close = () => useApp.setState({ quitPrompt: false });
  return (
    <AlertDialog open={open} onOpenChange={(o) => !o && close()}>
      <AlertDialogContent>
        <AlertDialogHeader>
          <AlertDialogTitle>还有修改没保存</AlertDialogTitle>
          <AlertDialogDescription>现在退出的话，这次的修改就没了。</AlertDialogDescription>
        </AlertDialogHeader>
        <AlertDialogFooter>
          <AlertDialogCancel>取消</AlertDialogCancel>
          <Button
            variant="destructive"
            onClick={() => {
              close();
              void invoke("force_quit");
            }}
          >
            不保存，退出
          </Button>
          <AlertDialogAction
            onClick={() => {
              close();
              void save({ thenQuit: true });
            }}
          >
            保存并退出
          </AlertDialogAction>
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  );
}

export function DiscardDialog() {
  const ask = useApp((s) => s.discardAsk);
  const close = () => useApp.setState({ discardAsk: null });
  return (
    <AlertDialog open={!!ask} onOpenChange={(o) => !o && close()}>
      <AlertDialogContent size="sm">
        <AlertDialogHeader>
          <AlertDialogTitle>放弃没保存的修改？</AlertDialogTitle>
          <AlertDialogDescription>当前存档还有修改没保存，继续的话这些修改就没了。</AlertDialogDescription>
        </AlertDialogHeader>
        <AlertDialogFooter>
          <AlertDialogCancel>取消</AlertDialogCancel>
          <AlertDialogAction
            variant="destructive"
            onClick={() => {
              const a = ask;
              close();
              if (a) void a();
            }}
          >
            放弃修改
          </AlertDialogAction>
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  );
}

export function DeleteDialog() {
  const ask = useApp((s) => s.deleteAsk);
  const close = () => useApp.setState({ deleteAsk: null });
  return (
    <AlertDialog open={!!ask} onOpenChange={(o) => !o && close()}>
      <AlertDialogContent size="sm">
        <AlertDialogHeader>
          <AlertDialogTitle>放生 {ask?.name}？</AlertDialogTitle>
          <AlertDialogDescription>没保存之前都可以反悔：重新打开存档就回来了。</AlertDialogDescription>
        </AlertDialogHeader>
        <AlertDialogFooter>
          <AlertDialogCancel>取消</AlertDialogCancel>
          <AlertDialogAction
            variant="destructive"
            onClick={() => {
              const a = ask;
              close();
              if (a) void deletePokemon(a.slot);
            }}
          >
            放生
          </AlertDialogAction>
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  );
}

/** 三代改版：换成种类没有的特性要改 ROM，说清楚影响范围再改。 */
export function RomAbilityDialog() {
  const ask = useApp((s) => s.romAbilityAsk);
  const close = () => useApp.setState({ romAbilityAsk: null });
  return (
    <AlertDialog open={!!ask} onOpenChange={(o) => !o && close()}>
      <AlertDialogContent>
        <AlertDialogHeader>
          <AlertDialogTitle>
            把{ask?.speciesName}的特性改成{ask?.abilityName}？
          </AlertDialogTitle>
          <AlertDialogDescription asChild>
            <div className="flex flex-col gap-2">
              <p>
                GBA 游戏的存档里没有“特性编号”，只记“用这个种类的第 1 个还是第 2 个特性”，具体是什么特性写在 ROM 的种类数据里。
                所以要把 ROM 里{ask?.speciesName}的第 2 个特性改掉，再让这只用第 2 个：
              </p>
              <ul className="list-disc pl-5">
                {ask?.replaced ? (
                  <li>
                    你其他用第 2 个特性（{ask.replaced}）的{ask.speciesName}也会一起变成{ask.abilityName}。
                  </li>
                ) : (
                  <li>
                    {ask?.speciesName}原来只有一个特性，你其他的{ask?.speciesName}不受影响。
                  </li>
                )}
                <li>
                  以后遇到的野生的、对手的{ask?.speciesName}，大约一半会是{ask?.abilityName}。
                </li>
                <li>进化后用的是进化型自己的第 2 个特性，不会带过去。</li>
                <li>ROM 马上就改好，不用等保存存档；第一次改之前会先把原版 ROM 备份到“存档备份”文件夹。</li>
                <li>改之前要先在模拟器里关闭这个游戏。</li>
              </ul>
            </div>
          </AlertDialogDescription>
        </AlertDialogHeader>
        <AlertDialogFooter>
          <AlertDialogCancel>取消</AlertDialogCancel>
          <AlertDialogAction
            onClick={() => {
              const a = ask;
              close();
              if (a) void patchRomAbility(a.slot, a.ability);
            }}
          >
            改 ROM
          </AlertDialogAction>
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  );
}

/** 三代改版：ROM 里改过的特性，可以一条一条撤回。 */
export function RomEditsDialog() {
  const open = useApp((s) => s.romEditsOpen);
  const romName = useApp((s) => s.info?.rom?.name);
  const [edits, setEdits] = useState<RomEdit[] | null>(null);
  const [busy, setBusy] = useState<string | null>(null);

  const load = () =>
    rpc<{ edits: RomEdit[] }>("romEdits")
      .then((r) => setEdits(r.edits))
      .catch((e) => {
        fail(e);
        setEdits([]);
      });

  useEffect(() => {
    if (open) void load();
    else setEdits(null);
  }, [open]);

  return (
    <Dialog open={open} onOpenChange={(o) => useApp.setState({ romEditsOpen: o })}>
      <DialogContent className="sm:max-w-lg">
        <DialogHeader>
          <DialogTitle>ROM 修改记录</DialogTitle>
          <DialogDescription>
            {romName ?? "ROM"} 和原版比改过的地方。撤回就改回原版的特性（要先在模拟器里关闭游戏）。
          </DialogDescription>
        </DialogHeader>
        {edits && edits.length === 0 ? (
          <Empty className="py-8">
            <EmptyHeader>
              <EmptyTitle>ROM 没有改过</EmptyTitle>
              <EmptyDescription>在特性里选了“要改 ROM”的特性后，修改会列在这里。</EmptyDescription>
            </EmptyHeader>
          </Empty>
        ) : (
          <div className="flex flex-col gap-2">
            {(edits ?? []).map((e) => {
              const key = `${e.species}-${e.slot}`;
              return (
                <div key={key} className="flex items-center gap-3 rounded-xl border border-border/60 bg-white/[0.02] px-3.5 py-2.5">
                  <div className="flex min-w-0 flex-1 flex-col gap-0.5">
                    <span className="truncate text-sm font-medium">
                      {e.speciesName} · 第 {e.slot} 个特性
                    </span>
                    <span className="text-xs text-muted-foreground">
                      原来 {e.fromName} → 现在 <span className="text-foreground">{e.toName}</span>
                      {e.inUse > 0 && ` · 存档里有 ${e.inUse} 只在用`}
                    </span>
                  </div>
                  <Button
                    variant="outline"
                    size="sm"
                    disabled={busy !== null}
                    onClick={async () => {
                      setBusy(key);
                      if (await revertRomEdit(e)) await load();
                      setBusy(null);
                    }}
                  >
                    撤回
                  </Button>
                </div>
              );
            })}
          </div>
        )}
      </DialogContent>
    </Dialog>
  );
}

export function SettingsDialog() {
  const open = useApp((s) => s.settingsOpen);
  const settings = useApp((s) => s.settings);
  const [busy, setBusy] = useState(false);

  const pick = async () => {
    const dir = await openDialog({ directory: true, multiple: false, title: "选择 PKHeX 源码文件夹" });
    if (typeof dir !== "string") return;
    setBusy(true);
    try {
      await setSpriteRoot(dir);
    } catch (e) {
      fail(e);
    } finally {
      setBusy(false);
    }
  };

  return (
    <Dialog open={open} onOpenChange={(o) => useApp.setState({ settingsOpen: o })}>
      <DialogContent className="sm:max-w-lg">
        <DialogHeader>
          <DialogTitle>设置</DialogTitle>
          <DialogDescription>只影响这台电脑上的 PKHeX Mac。</DialogDescription>
        </DialogHeader>
        <FieldGroup>
          <Field>
            <FieldLabel>宝可梦图片</FieldLabel>
            <div className="flex items-center gap-2 rounded-lg border bg-black/15 px-3 py-2">
              <ImageIcon className="size-4 shrink-0 text-muted-foreground" />
              <span className="min-w-0 flex-1 truncate font-mono text-xs select-text" title={settings?.spriteDir}>
                {settings?.spriteDir ?? "未设置（显示文字头像）"}
              </span>
              {settings?.spriteRoot && (
                <Button variant="ghost" size="icon-xs" aria-label="清除" onClick={() => void setSpriteRoot(null).catch(fail)}>
                  <XIcon />
                </Button>
              )}
            </div>
            <div>
              <Button variant="secondary" size="sm" disabled={busy} onClick={() => void pick()}>
                <FolderOpenIcon data-icon="inline-start" />
                选择文件夹…
              </Button>
            </div>
            <FieldDescription>
              程序本身不带任何宝可梦图片。如果你电脑上有 PKHeX 的源码（GitHub 上的 kwsch/PKHeX），选它的根目录，
              这里就会显示和 PKHeX 一样的精灵图。
            </FieldDescription>
          </Field>
          <FieldSeparator />
          <Field>
            <FieldLabel>存档备份</FieldLabel>
            <div className="flex items-center gap-2">
              <span className="min-w-0 flex-1 truncate font-mono text-xs text-muted-foreground select-text">
                {settings?.backupFolder}
              </span>
              <Button
                variant="outline"
                size="sm"
                onClick={() => settings && void revealItemInDir(settings.backupFolder).catch(() => fail("还没有备份（第一次保存时才会创建）"))}
              >
                在访达中显示
              </Button>
            </div>
            <FieldDescription>每次保存前，都会把原来的存档复制一份到这里。改 ROM 前的原版 ROM 放在里面的“ROM 原版”文件夹，不会被清理。</FieldDescription>
          </Field>
          <Field orientation="horizontal">
            <FieldLabel htmlFor="keep-backups" className="flex-1">
              每个存档保留最近几份备份
            </FieldLabel>
            <NumberInput
              id="keep-backups"
              className="w-20"
              min={1}
              max={99}
              value={settings?.keepBackups ?? 3}
              onCommit={(v) => void setKeepBackups(v)}
            />
          </Field>
        </FieldGroup>
      </DialogContent>
    </Dialog>
  );
}
