import { invoke } from "@tauri-apps/api/core";
import { open as openDialog } from "@tauri-apps/plugin-dialog";
import { toast } from "sonner";
import { create } from "zustand";
import {
  type AppSettings,
  type Detail,
  type EmptyDetail,
  type EmulatorStatus,
  type Lists,
  type RomEdit,
  type SaveInfo,
  type SaveResult,
  type Slot,
  type Storage,
  type Summary,
  rpc,
  sameSlot,
  setDirtyListener,
} from "./api";
import { type Lang, applyLang, getLang, t } from "./i18n";

export type View = "pokemon" | "bag" | "trainer";

interface AppState {
  info: SaveInfo | null;
  lists: Lists | null;
  settings: AppSettings | null;
  dirty: boolean;
  view: View;
  box: number;
  storage: Storage | null;
  selected: Slot | null;
  detail: Detail | EmptyDetail | null;
  emulator: EmulatorStatus | null;
  /** 正在等用户确认的保存（模拟器在用这个存档） */
  saveConfirm: { message: string; path?: string; thenQuit?: boolean } | null;
  quitPrompt: boolean;
  settingsOpen: boolean;
  /** ROM 修改记录对话框 */
  romEditsOpen: boolean;
  /** 等用户确认删除的格子 */
  deleteAsk: { slot: Slot; name: string } | null;
  /** 三代改版换成种类没有的特性：要改 ROM，先确认 */
  romAbilityAsk: { slot: Slot; ability: number; abilityName: string; speciesName: string; replaced: string | null } | null;
  /** 有没保存的修改，等用户确认是否放弃 */
  discardAsk: (() => Promise<void> | void) | null;
  /** 每次存档内容整体变化（打开、保存、整体操作）时 +1，各页面据此重新拉数据 */
  epoch: number;
}

export const useApp = create<AppState>(() => ({
  info: null,
  lists: null,
  settings: null,
  dirty: false,
  view: "pokemon",
  box: 0,
  storage: null,
  selected: null,
  detail: null,
  emulator: null,
  saveConfirm: null,
  quitPrompt: false,
  settingsOpen: false,
  romEditsOpen: false,
  deleteAsk: null,
  romAbilityAsk: null,
  discardAsk: null,
  epoch: 0,
}));

const set = useApp.setState;
const get = useApp.getState;

setDirtyListener((dirty) => {
  if (get().dirty !== dirty) set({ dirty });
});

export const fail = (e: unknown) => toast.error(e instanceof Error ? e.message : String(e));

// ───────── 设置 / 精灵图 ─────────

async function applySettings(s: AppSettings) {
  if (s.spriteDir) await invoke("allow_asset_dir", { path: s.spriteDir }).catch(() => {});
  // 语言以后台为准（没选过就是系统语言）。旧版后台没有这一项（开发版换后台之前）
  if (s.language && s.language !== getLang()) applyLang(s.language);
  set({ settings: s });
}

/** 切换界面语言：后台的游戏名字（种类、招式……）和界面文字一起换，打开着的存档重新拉一遍数据。 */
export async function setLanguage(lang: Lang) {
  try {
    const s = await rpc<AppSettings>("setLanguage", { language: lang });
    applyLang(lang);
    set({ settings: s });
    const { info, selected, box } = get();
    if (!info) return;
    const [next, lists] = await Promise.all([rpc<SaveInfo>("info"), rpc<Lists>("lists")]);
    lists.species.sort((a, b) => a.v - b.v);
    set((st) => ({ info: next, lists, epoch: st.epoch + 1 }));
    await refreshStorage(box);
    if (selected) await select(selected);
  } catch (e) {
    fail(e);
  }
}

export async function loadSettings() {
  try {
    await applySettings(await rpc<AppSettings>("settings"));
  } catch (e) {
    fail(e);
  }
}

export async function setSpriteRoot(path: string | null) {
  const s = await rpc<AppSettings>("setSpriteRoot", { path });
  await applySettings(s);
  if (get().info) {
    set((st) => ({ epoch: st.epoch + 1 }));
    await refreshStorage();
    await refreshDetail();
  }
}

// ───────── 存档 ─────────

export async function openSave(path: string) {
  try {
    await showSave(await rpc<SaveInfo>("open", { path }));
  } catch (e) {
    fail(e);
  }
}

/** 开发时页面刷新了，但后台进程里的存档还开着（可能有没保存的修改）：接着显示它。 */
export async function restoreSession() {
  let info: SaveInfo;
  try {
    info = await rpc<SaveInfo>("info");
  } catch {
    return; // 没有打开的存档
  }
  try {
    await showSave(info);
  } catch (e) {
    fail(e);
  }
}

async function showSave(info: SaveInfo) {
  const lists = await rpc<Lists>("lists");
  lists.species.sort((a, b) => a.v - b.v); // 种类按图鉴编号排
  set((st) => ({
    info,
    lists,
    box: info.currentBox,
    view: st.info ? st.view : "pokemon",
    selected: null,
    detail: null,
    storage: null,
    epoch: st.epoch + 1,
  }));
  await refreshStorage();
  await select({ party: true, box: 0, index: 0 });
}

/** 三代改版：选对应的 ROM（.gba），种类、招式等按 ROM 里的数据显示。 */
export async function setRom(path?: string) {
  try {
    if (!path) {
      const picked = await openDialog({ multiple: false, directory: false, title: t("选择这个存档对应的 ROM", "Choose the ROM for this save"), filters: [{ name: "GBA ROM", extensions: ["gba"] }] });
      if (typeof picked !== "string") return;
      path = picked;
    }
    const info = await rpc<SaveInfo>("setRom", { path });
    const lists = await rpc<Lists>("lists");
    lists.species.sort((a, b) => a.v - b.v);
    set((st) => ({ info, lists, detail: null, epoch: st.epoch + 1 }));
    await refreshStorage();
    await select(get().selected ?? { party: true, box: 0, index: 0 });
    toast.success(t(`已读取 ROM：${info.rom?.name ?? ""}`, `Loaded ROM: ${info.rom?.name ?? ""}`));
  } catch (e) {
    fail(e);
  }
}

export async function reloadSave() {
  const info = get().info;
  if (info) await openSave(info.path);
}

export function closeSave() {
  set((st) => ({ info: null, lists: null, storage: null, selected: null, detail: null, epoch: st.epoch + 1 }));
}

/** 保存。返回 true 表示真的写进文件了。 */
export async function save(opts: { path?: string; force?: boolean; thenQuit?: boolean } = {}): Promise<boolean> {
  try {
    const r = await rpc<SaveResult>("save", { path: opts.path ?? null, force: !!opts.force });
    if (r.status === "confirm") {
      set({ saveConfirm: { message: r.message, path: opts.path, thenQuit: opts.thenQuit } });
      return false;
    }
    const name = r.path.split("/").pop();
    toast.success(opts.path ? t(`已另存为 ${name}`, `Saved as ${name}`) : t("已保存", "Saved"), {
      description: r.reloadHint
        ? t("DeSmuME 还开着这个存档：回模拟器重新载入 ROM 就能看到修改。", "DeSmuME still has this save open: reload the ROM in the emulator to see the changes.")
        : r.backup
          ? t("原来的存档已经备份好了。", "The previous save has been backed up.")
          : undefined,
    });
    if (opts.path) {
      const info = await rpc<SaveInfo>("info").catch(() => null);
      if (info) set({ info });
    }
    if (opts.thenQuit) await invoke("force_quit");
    return true;
  } catch (e) {
    fail(e);
    return false;
  }
}

// ───────── 队伍 / 盒子 ─────────

export async function refreshStorage(box = get().box) {
  if (!get().info) return;
  try {
    const storage = await rpc<Storage>("storage", { box });
    set({ storage, box: storage.box });
  } catch (e) {
    fail(e);
  }
}

export async function setBox(box: number) {
  const n = get().info?.boxCount ?? 1;
  await refreshStorage(((box % n) + n) % n);
}

let selectToken = 0;
export async function select(slot: Slot) {
  const token = ++selectToken;
  set({ selected: slot });
  try {
    const detail = await rpc<Detail | EmptyDetail>("pokemon", { slot });
    if (token === selectToken) set({ detail, selected: detail.slot });
  } catch (e) {
    if (token === selectToken) fail(e);
  }
}

export async function refreshDetail() {
  const s = get().selected;
  if (s) await select(s);
}

/** 把某个格子的概要换成新的（编辑后不用整页重新拉）。 */
function patchSummary(summary: Summary) {
  const st = get().storage;
  if (!st) return;
  const s = summary.slot;
  if (s.party) {
    const party = st.party.slice();
    party[s.index] = summary;
    set({ storage: { ...st, party } });
  } else if (s.box === st.box) {
    const slots = st.slots.slice();
    slots[s.index] = summary;
    set({ storage: { ...st, slots } });
  }
}

function applyDetail(detail: Detail | EmptyDetail) {
  set({ detail, selected: detail.slot });
  if (!detail.empty) patchSummary(detail.summary);
}

export async function edit(field: string, value?: unknown, index?: number) {
  const slot = get().selected;
  if (!slot) return;
  try {
    applyDetail(await rpc<Detail>("edit", { slot, field, value: value ?? null, index: index ?? -1 }));
  } catch (e) {
    fail(e);
    await refreshDetail(); // 把界面恢复成实际的值
  }
}

/** 三代改版：改 ROM 里这个种类的第二特性，再让这只用第二特性。 */
export async function patchRomAbility(slot: Slot, ability: number) {
  try {
    const r = await rpc<{ detail: Detail; backup?: string }>("patchRomAbility", { slot, ability });
    if (sameSlot(get().selected, slot)) applyDetail(r.detail);
    await refreshStorage();
    toast.success(t(`特性改成了${r.detail.abilityName ?? ""}`, `Ability changed to ${r.detail.abilityName ?? ""}`), {
      description: r.backup ? t("原版 ROM 已备份到“存档备份”文件夹。", "The original ROM was backed up to the save backups folder.") : undefined,
      action: { label: t("ROM 修改记录", "ROM edits"), onClick: () => useApp.setState({ romEditsOpen: true }) },
    });
  } catch (e) {
    fail(e);
    await refreshDetail();
  }
}

/** 撤回一个 ROM 特性修改。返回是否成功。 */
export async function revertRomEdit(e: RomEdit): Promise<boolean> {
  try {
    const r = await rpc<{ fixedCount: number }>("revertRomEdit", { species: e.species, slot: e.slot });
    await refreshStorage();
    await refreshDetail();
    toast.success(t(`${e.speciesName}的第 ${e.slot} 个特性改回了${e.fromName}`, `${e.speciesName}'s ability ${e.slot} is back to ${e.fromName}`), {
      description:
        r.fixedCount > 0
          ? t(
              `存档里有 ${r.fixedCount} 只${e.speciesName}原来用的是第 2 个特性，已经改回第 1 个，记得保存存档。`,
              `${r.fixedCount} ${e.speciesName} in the save used ability 2 and now use ability 1. Remember to save.`,
            )
          : undefined,
    });
    return true;
  } catch (err) {
    fail(err);
    return false;
  }
}

export async function setKeepBackups(count: number) {
  try {
    await applySettings(await rpc<AppSettings>("setKeepBackups", { count }));
  } catch (e) {
    fail(e);
  }
}

async function afterStructureChange(next?: Slot) {
  await refreshStorage();
  if (next) await select(next);
}

export async function movePokemon(from: Slot, to: Slot) {
  if (sameSlot(from, to)) return;
  try {
    const r = await rpc<{ select: Slot }>("move", { from, to });
    await afterStructureChange(r.select);
  } catch (e) {
    fail(e);
  }
}

export async function createPokemon(species: number, level: number) {
  const slot = get().selected;
  if (!slot) return;
  try {
    const d = await rpc<Detail>("create", { slot, species, level });
    await afterStructureChange(d.slot);
    toast.success(t(`放进了一只 ${d.speciesName}`, `Added ${d.speciesName}`));
  } catch (e) {
    fail(e);
  }
}

/** 有没保存的修改时，先问一下再做 action。 */
export async function guardDirty(action: () => Promise<void> | void) {
  if (get().dirty) set({ discardAsk: action });
  else await action();
}

export function askDelete(slot: Slot, name: string) {
  set({ deleteAsk: { slot, name } });
}

export async function deletePokemon(slot = get().selected) {
  if (!slot) return;
  try {
    const r = await rpc<{ select: Slot }>("delete", { slot });
    await afterStructureChange(r.select);
  } catch (e) {
    fail(e);
  }
}

export async function revertPokemon() {
  const slot = get().selected;
  if (!slot) return;
  try {
    const d = await rpc<Detail | EmptyDetail>("revert", { slot });
    await afterStructureChange(d.slot);
    toast(t("已恢复成存档里原来的样子", "Restored to how it is in the save file"));
  } catch (e) {
    fail(e);
  }
}

export async function copyPokemon(slot = get().selected) {
  if (!slot) return;
  try {
    const r = await rpc<{ name: string }>("copy", { slot });
    toast(t(`已复制 ${r.name}`, `Copied ${r.name}`), { description: t("选一个格子，点“粘贴”放进去。", "Pick a slot and click Paste to put it there.") });
  } catch (e) {
    fail(e);
  }
}

export async function pastePokemon(slot = get().selected) {
  if (!slot) return;
  try {
    const d = await rpc<Detail>("paste", { slot });
    await afterStructureChange(d.slot);
  } catch (e) {
    fail(e);
  }
}

export async function importPokemon(path: string, slot = get().selected) {
  if (!slot) return;
  try {
    const d = await rpc<Detail>("import", { slot, path });
    await afterStructureChange(d.slot);
    toast.success(t(`导入了 ${d.speciesName}`, `Imported ${d.speciesName}`));
  } catch (e) {
    fail(e);
  }
}

export async function exportPokemon(path: string, slot = get().selected) {
  if (!slot) return;
  try {
    await rpc("export", { slot, path });
    toast.success(t("已导出", "Exported"), { description: path.split("/").pop() });
  } catch (e) {
    fail(e);
  }
}

// ───────── 模拟器状态 ─────────

/**
 * 开发版：dev.sh 编译了新版后台，而且没有没保存的修改时，重新打开存档换上新版
 * （Rust 那边在 open 时换进程），再回到原来的盒子和位置。
 */
let devUpdating = false;
export async function devUpdateBackend(): Promise<boolean> {
  if (!import.meta.env.DEV || devUpdating || get().dirty) return false;
  let outdated: boolean;
  try {
    outdated = (await rpc<{ outdated: boolean }>("devStatus")).outdated;
  } catch {
    outdated = true; // 旧版后台还没有这个请求
  }
  const { info, dirty, selected, box } = get();
  if (!outdated || dirty) return false;
  devUpdating = true;
  try {
    if (!info) {
      // 首页：Rust 在收到 open 时换新版后台。路径是空的，新后台会报错，忽略就好
      await rpc("open", { path: "" }).catch(() => undefined);
      await loadSettings();
      return true;
    }
    await openSave(info.path);
    if (!get().info) return true;
    await loadSettings();
    set({ box });
    await refreshStorage();
    if (selected) await select(selected);
    toast(t("后台已更新到新版", "Backend updated to the new build"));
    return true;
  } finally {
    devUpdating = false;
  }
}

export async function pollEmulator() {
  try {
    const emulator = await rpc<EmulatorStatus>("emulatorStatus");
    const prev = get().emulator;
    if (
      !prev ||
      prev.running !== emulator.running ||
      prev.playingThisSave !== emulator.playingThisSave ||
      prev.holdsThisSave !== emulator.holdsThisSave
    )
      set({ emulator });
  } catch {
    // 查不到就算了
  }
}
