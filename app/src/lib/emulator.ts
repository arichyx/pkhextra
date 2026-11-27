import { invoke } from "@tauri-apps/api/core";
import { t } from "./i18n";
import type { EmulatorStatus, FoundSave } from "./api";

// Optional emulator support. The editor never depends on it: any save file opens and saves.
// Detection lives in the Rust layer (src-tauri/src/emulators); this file only asks it and words the advice.

/** Whether a known emulator is running a game with this file. Samples CPU use for `sampleMs` (500 by default). */
export const emulatorStatus = (path?: string | null, sampleMs?: number) =>
  invoke<EmulatorStatus>("emulator_status", { savePath: path ?? null, sampleMs: sampleMs ?? null });

/** Saves the known emulators have used, for the home page. */
export const findEmulatorSaves = () => invoke<FoundSave[]>("find_emulator_saves");

const join = (...parts: string[]) => parts.filter(Boolean).join(" ");

/** Shown in the banner while a game is running this save. */
export function emulatorAdvice(e: EmulatorStatus): string {
  return t(
    join(`可以先改，但保存前请先${e.closeGame?.zh ?? "关闭游戏"}，不然游戏下次存档会把修改覆盖掉。`, e.afterReopen?.zh ?? ""),
    join(`You can edit now, but ${e.closeGame?.en ?? "close the game"} before saving, or the game's next save will overwrite your changes.`, e.afterReopen?.en ?? ""),
  );
}

/** Asked before saving over a file a game is running. */
export function emulatorConfirmMessage(e: EmulatorStatus): string {
  const name = e.name ?? t("模拟器", "An emulator");
  return t(
    join(`${name} 正在用这个存档运行游戏。现在保存的话，游戏下次存档会把这次修改覆盖掉。请先${e.closeGame?.zh ?? "关闭游戏"}再保存。`, e.afterReopen?.zh ?? ""),
    join(
      `${name} is running a game with this save. If you save now, the game's next save will overwrite these changes. Please ${e.closeGame?.en ?? "close the game"} first.`,
      e.afterReopen?.en ?? "",
    ),
  );
}

/** Before changing a ROM: it can't be edited while an emulator has this game open. Throws with an explanation. */
export async function ensureRomClosed(savePath: string, romPath?: string | null) {
  const [sav, rom] = await Promise.all([emulatorStatus(savePath, 300), romPath ? emulatorStatus(romPath, 300) : null]);
  // After mGBA closes the game it releases the save but keeps the ROM mapped (CPU near 0), so merely holding the ROM
  // doesn't count: the emulator must hold the ROM and be running a game.
  const running = sav.playingThisSave ? sav : rom?.running && rom.holdsThisSave && rom.busy ? rom : null;
  if (running) {
    const name = running.name ?? "";
    throw new Error(
      t(`${name} 正开着这个游戏。先在模拟器里关闭游戏，再改 ROM。`, `${name} is running this game. Close the game in the emulator before changing the ROM.`),
    );
  }
}
