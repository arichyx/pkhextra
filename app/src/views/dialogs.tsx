import { useEffect, useState } from "react";
import { invoke } from "@tauri-apps/api/core";
import { revealItemInDir } from "@tauri-apps/plugin-opener";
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
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";
import { rpc, type RomEdit } from "@/lib/api";
import { type Lang, useLang, useT } from "@/lib/i18n";
import { deletePokemon, fail, patchRomAbility, revertRomEdit, save, setKeepBackups, setLanguage, useApp } from "@/lib/store";

/** Confirms before saving while an emulator is running a game with this save, or when the file changed on disk. */
export function SaveConfirmDialog() {
  const ask = useApp((s) => s.saveConfirm);
  const t = useT();
  const close = () => useApp.setState({ saveConfirm: null });
  return (
    <AlertDialog open={!!ask} onOpenChange={(o) => !o && close()}>
      <AlertDialogContent>
        <AlertDialogHeader>
          <AlertDialogTitle>
            {ask?.kind === "changed" ? t("存档文件已被改动", "The save file has changed") : t("游戏正在运行这个存档", "A game is running this save")}
          </AlertDialogTitle>
          <AlertDialogDescription>{ask?.message}</AlertDialogDescription>
        </AlertDialogHeader>
        <AlertDialogFooter>
          <AlertDialogCancel>{t("先不保存", "Don't Save Yet")}</AlertDialogCancel>
          <AlertDialogAction
            variant="destructive"
            onClick={() => {
              const a = ask;
              close();
              if (a) void save({ path: a.path, force: true, thenQuit: a.thenQuit });
            }}
          >
            {t("仍然保存", "Save Anyway")}
          </AlertDialogAction>
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  );
}

/** Unsaved changes remain when closing the window / ⌘Q. */
export function QuitDialog() {
  const open = useApp((s) => s.quitPrompt);
  const t = useT();
  const close = () => useApp.setState({ quitPrompt: false });
  return (
    <AlertDialog open={open} onOpenChange={(o) => !o && close()}>
      <AlertDialogContent>
        <AlertDialogHeader>
          <AlertDialogTitle>{t("还有修改没保存", "You have unsaved changes")}</AlertDialogTitle>
          <AlertDialogDescription>{t("现在退出的话，这次的修改就没了。", "If you quit now, these changes will be lost.")}</AlertDialogDescription>
        </AlertDialogHeader>
        <AlertDialogFooter>
          <AlertDialogCancel>{t("取消", "Cancel")}</AlertDialogCancel>
          <Button
            variant="destructive"
            onClick={() => {
              close();
              void invoke("force_quit");
            }}
          >
            {t("不保存，退出", "Quit Without Saving")}
          </Button>
          <AlertDialogAction
            onClick={() => {
              close();
              void save({ thenQuit: true });
            }}
          >
            {t("保存并退出", "Save and Quit")}
          </AlertDialogAction>
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  );
}

export function DiscardDialog() {
  const ask = useApp((s) => s.discardAsk);
  const t = useT();
  const close = () => useApp.setState({ discardAsk: null });
  return (
    <AlertDialog open={!!ask} onOpenChange={(o) => !o && close()}>
      <AlertDialogContent size="sm">
        <AlertDialogHeader>
          <AlertDialogTitle>{t("放弃没保存的修改？", "Discard unsaved changes?")}</AlertDialogTitle>
          <AlertDialogDescription>
            {t("当前存档还有修改没保存，继续的话这些修改就没了。", "This save has unsaved changes. If you continue, they will be lost.")}
          </AlertDialogDescription>
        </AlertDialogHeader>
        <AlertDialogFooter>
          <AlertDialogCancel>{t("取消", "Cancel")}</AlertDialogCancel>
          <AlertDialogAction
            variant="destructive"
            onClick={() => {
              const a = ask;
              close();
              if (a) void a();
            }}
          >
            {t("放弃修改", "Discard Changes")}
          </AlertDialogAction>
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  );
}

export function DeleteDialog() {
  const ask = useApp((s) => s.deleteAsk);
  const t = useT();
  const close = () => useApp.setState({ deleteAsk: null });
  return (
    <AlertDialog open={!!ask} onOpenChange={(o) => !o && close()}>
      <AlertDialogContent size="sm">
        <AlertDialogHeader>
          <AlertDialogTitle>{t(`放生 ${ask?.name ?? ""}？`, `Release ${ask?.name ?? ""}?`)}</AlertDialogTitle>
          <AlertDialogDescription>
            {t("没保存之前都可以反悔：重新打开存档就回来了。", "You can take it back until you save: just reopen the save file.")}
          </AlertDialogDescription>
        </AlertDialogHeader>
        <AlertDialogFooter>
          <AlertDialogCancel>{t("取消", "Cancel")}</AlertDialogCancel>
          <AlertDialogAction
            variant="destructive"
            onClick={() => {
              const a = ask;
              close();
              if (a) void deletePokemon(a.slot);
            }}
          >
            {t("放生", "Release")}
          </AlertDialogAction>
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  );
}

/** Gen 3 hacks: switching to an ability the species doesn't have edits the ROM; state the impact before doing it. */
export function RomAbilityDialog() {
  const ask = useApp((s) => s.romAbilityAsk);
  const t = useT();
  const close = () => useApp.setState({ romAbilityAsk: null });
  const sp = ask?.speciesName ?? "";
  const ab = ask?.abilityName ?? "";
  return (
    <AlertDialog open={!!ask} onOpenChange={(o) => !o && close()}>
      <AlertDialogContent>
        <AlertDialogHeader>
          <AlertDialogTitle>{t(`把${sp}的特性改成${ab}？`, `Change ${sp}'s ability to ${ab}?`)}</AlertDialogTitle>
          <AlertDialogDescription asChild>
            <div className="flex flex-col gap-2">
              <p>
                {t(
                  `GBA 游戏的存档里没有“特性编号”，只记“用这个种类的第 1 个还是第 2 个特性”，具体是什么特性写在 ROM 的种类数据里。所以要把 ROM 里${sp}的第 2 个特性改掉，再让这只用第 2 个：`,
                  `GBA saves don't store an ability ID, only whether the species' first or second ability is used. The abilities themselves live in the ROM's species data, so the ROM's second ability for ${sp} is changed and this one is set to use it:`,
                )}
              </p>
              <ul className="list-disc pl-5">
                {ask?.replaced ? (
                  <li>
                    {t(
                      `你其他用第 2 个特性（${ask.replaced}）的${sp}也会一起变成${ab}。`,
                      `Your other ${sp} using the second ability (${ask.replaced}) will also get ${ab}.`,
                    )}
                  </li>
                ) : (
                  <li>{t(`${sp}原来只有一个特性，你其他的${sp}不受影响。`, `${sp} had only one ability, so your other ${sp} are not affected.`)}</li>
                )}
                <li>{t(`以后遇到的野生的、对手的${sp}，大约一半会是${ab}。`, `About half of the wild and opponents' ${sp} you meet will have ${ab}.`)}</li>
                <li>{t("进化后用的是进化型自己的第 2 个特性，不会带过去。", "After evolving it uses the evolution's own second ability; the change doesn't carry over.")}</li>
                <li>
                  {t(
                    "ROM 马上就改好，不用等保存存档；第一次改之前会先把原版 ROM 备份到“存档备份”文件夹。",
                    "The ROM is changed right away, without saving the save file. Before the first change, the original ROM is backed up to the save backups folder.",
                  )}
                </li>
                <li>{t("改之前要先在模拟器里关闭这个游戏。", "Close this game in the emulator first.")}</li>
              </ul>
            </div>
          </AlertDialogDescription>
        </AlertDialogHeader>
        <AlertDialogFooter>
          <AlertDialogCancel>{t("取消", "Cancel")}</AlertDialogCancel>
          <AlertDialogAction
            onClick={() => {
              const a = ask;
              close();
              if (a) void patchRomAbility(a.slot, a.ability);
            }}
          >
            {t("改 ROM", "Change ROM")}
          </AlertDialogAction>
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  );
}

/** Gen 3 hacks: abilities changed in the ROM can be reverted one by one. */
export function RomEditsDialog() {
  const open = useApp((s) => s.romEditsOpen);
  const romName = useApp((s) => s.info?.rom?.name);
  const [edits, setEdits] = useState<RomEdit[] | null>(null);
  const [busy, setBusy] = useState<string | null>(null);
  const t = useT();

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
          <DialogTitle>{t("ROM 修改记录", "ROM Edits")}</DialogTitle>
          <DialogDescription>
            {t(
              `${romName ?? "ROM"} 和原版比改过的地方。撤回就改回原版的特性（要先在模拟器里关闭游戏）。`,
              `What ${romName ?? "the ROM"} changes compared with the original. Reverting restores the original ability (close the game in the emulator first).`,
            )}
          </DialogDescription>
        </DialogHeader>
        {edits && edits.length === 0 ? (
          <Empty className="py-8">
            <EmptyHeader>
              <EmptyTitle>{t("ROM 没有改过", "The ROM has no edits")}</EmptyTitle>
              <EmptyDescription>
                {t("在特性里选了“要改 ROM”的特性后，修改会列在这里。", "When you pick an ability marked “Needs ROM edit”, the change shows up here.")}
              </EmptyDescription>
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
                      {t(`${e.speciesName} · 第 ${e.slot} 个特性`, `${e.speciesName} · Ability ${e.slot}`)}
                    </span>
                    <span className="text-xs text-muted-foreground">
                      {t(`原来 ${e.fromName} → 现在 `, `Was ${e.fromName} → now `)}
                      <span className="text-foreground">{e.toName}</span>
                      {e.inUse > 0 && t(` · 存档里有 ${e.inUse} 只在用`, ` · ${e.inUse} in the save use it`)}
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
                    {t("撤回", "Revert")}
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
  const t = useT();
  const lang = useLang();

  return (
    <Dialog open={open} onOpenChange={(o) => useApp.setState({ settingsOpen: o })}>
      <DialogContent className="sm:max-w-lg">
        <DialogHeader>
          <DialogTitle>{t("设置", "Settings")}</DialogTitle>
          <DialogDescription>{t("只影响这台电脑上的 PKHeXtra。", "Applies to PKHeXtra on this Mac only.")}</DialogDescription>
        </DialogHeader>
        <FieldGroup>
          <Field>
            {/* Written in both languages so someone who can't read the current one can still find it */}
            <FieldLabel>界面语言 · Language</FieldLabel>
            <ToggleGroup
              type="single"
              variant="outline"
              spacing={0}
              value={lang}
              onValueChange={(v) => v && v !== lang && void setLanguage(v as Lang)}
              className="w-full"
            >
              <ToggleGroupItem value="zh" className="flex-1">
                简体中文
              </ToggleGroupItem>
              <ToggleGroupItem value="en" className="flex-1">
                English
              </ToggleGroupItem>
            </ToggleGroup>
            <FieldDescription>
              {t("宝可梦、招式、特性、道具的名字也会跟着换。", "Names of Pokémon, moves, abilities and items switch too.")}
            </FieldDescription>
          </Field>
          <FieldSeparator />
          <Field>
            <FieldLabel>{t("宝可梦图片", "Pokémon Images")}</FieldLabel>
            <FieldDescription>
              {settings?.spriteDir
                ? t("已内置宝可梦、道具和精灵球图片，无需下载，离线也能显示。", "Pokémon, item and Poké Ball images are included and work offline. No download is needed.")
                : t("图片资源缺失，请重新安装应用。", "Image resources are missing. Please reinstall the app.")}
            </FieldDescription>
          </Field>
          <FieldSeparator />
          <Field>
            <FieldLabel>{t("存档备份", "Save Backups")}</FieldLabel>
            <div className="flex items-center gap-2">
              <span className="min-w-0 flex-1 truncate font-mono text-xs text-muted-foreground select-text">
                {settings?.backupFolder}
              </span>
              <Button
                variant="outline"
                size="sm"
                onClick={() => settings && void revealItemInDir(settings.backupFolder).catch(() => fail(t("还没有备份（第一次保存时才会创建）", "No backups yet (created the first time you save)")))}
              >
                {t("在访达中显示", "Show in Finder")}
              </Button>
            </div>
            <FieldDescription>
              {t(
                "每次保存前，都会把原来的存档复制一份到这里。改 ROM 前的原版 ROM 放在里面的“ROM 原版”文件夹，不会被清理。",
                "Before every save, the previous save file is copied here. The original ROM from before any ROM edit is kept in the “ROM 原版” folder inside and is never cleaned up.",
              )}
            </FieldDescription>
          </Field>
          <Field orientation="horizontal">
            <FieldLabel htmlFor="keep-backups" className="flex-1">
              {t("每个存档保留最近几份备份", "Backups to keep per save")}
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
