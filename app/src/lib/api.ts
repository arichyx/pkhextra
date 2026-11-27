import { convertFileSrc, invoke } from "@tauri-apps/api/core";
import { getLang } from "./i18n";

// ───────── Data returned by the backend process (C# / PKHeX.Core) ─────────

export type Slot = { party: boolean; box: number; index: number };

export interface SaveListItem {
  path: string;
  name: string;
  modified: string;
  game?: string;
  trainer?: string;
  time?: string;
  /** Which emulator it was found in (none for recently opened) */
  emulator?: string;
  /** Opened here recently */
  recent?: boolean;
}

export interface AppSettings {
  spriteRoot?: string;
  spriteDir?: string;
  backupFolder: string;
  /** How many recent backups to keep per save */
  keepBackups: number;
  /** UI language; null until one is chosen */
  language?: "zh" | "en" | null;
}

/** Gen 3 hacks: an ability changed in the ROM */
export interface RomEdit {
  species: number;
  speciesName: string;
  /** Which ability slot (1 or 2) */
  slot: number;
  fromName: string;
  toName: string;
  /** How many Pokémon in the save currently use this ability */
  inUse: number;
}

export interface SaveInfo {
  path: string;
  fileName: string;
  game: string;
  baseGame: string;
  generation: number;
  trainer: string;
  /** Gen 3 hacks: the data comes from this ROM */
  rom?: { name: string; path: string };
  /** Gen 3 hack with no ROM yet; Pokémon can't be edited */
  needsRom: boolean;
  /** Whether a legality check is possible (not for hack games) */
  legality: boolean;
  tid: number;
  sid: number;
  boxCount: number;
  boxSlotCount: number;
  partyCount: number;
  currentBox: number;
  boxNames: string[];
  chineseTable: boolean;
  unknownHack: boolean;
  chineseUnicode: boolean;
  sprites: boolean;
  backupFolder: string;
}

export interface Opt {
  v: number;
  t: string;
  /** Another name (when a hack uses a fan translation, this is the official translation); search finds it too */
  a?: string | null;
}
export interface MoveOpt extends Opt {
  type: number;
}
export interface BallOpt extends Opt {
  sprite?: string;
}
export interface NatureOpt extends Opt {
  up: number;
  down: number;
}

export interface Lists {
  species: Opt[];
  moves: MoveOpt[];
  items: Opt[];
  balls: BallOpt[];
  natures: NatureOpt[];
  types: string[];
  /** From Gen 4 any ability can be set */
  abilities: Opt[];
}

export interface EmptySummary {
  slot: Slot;
  empty: true;
}

export interface FilledSummary {
  slot: Slot;
  empty: false;
  species: number;
  form: number;
  name: string;
  nickname: string;
  nicknamed: boolean;
  level: number;
  shiny: boolean;
  gender: number;
  egg: boolean;
  heldItem: number;
  heldItemName?: string;
  types: number[];
  sprite?: string;
}

export type Summary = EmptySummary | FilledSummary;

export interface Storage {
  partyCount: number;
  party: Summary[];
  box: number;
  boxName: string;
  slots: Summary[];
}

export interface MoveSlot {
  id: number;
  name?: string;
  type: number;
  ppUps: number;
  pp: number;
  ppMax: number;
}

export interface Ability {
  index: number;
  name: string;
  hidden: boolean;
}

export interface Detail {
  slot: Slot;
  empty: false;
  summary: FilledSummary;
  location: string;
  format: number;
  species: number;
  speciesName: string;
  form: number;
  forms: string[];
  nickname: string;
  nicknamed: boolean;
  level: number;
  exp: number;
  expLevel: number;
  expNext: number;
  expMax: number;
  nature: number;
  abilityIndex: number;
  abilities: Ability[];
  abilityName?: string;
  abilityId: number;
  /** Can be changed to any ability (from Gen 4) */
  abilityFree: boolean;
  /** Gen 3 hacks: switching to an ability the species doesn't have means editing the ROM */
  abilityRom?: boolean;
  /** The current ability isn't one the species natively has */
  abilityCustom: boolean;
  heldItem: number;
  heldItemName?: string;
  heldItemSprite?: string;
  gender: number;
  dualGender: boolean;
  shiny: boolean;
  ball: number;
  ballSprite?: string;
  friendship: number;
  egg: boolean;
  types: number[];
  ivs: number[];
  evs: number[];
  bases: number[];
  stats: number[];
  maxIV: number;
  maxEV: number;
  evTotal: number;
  evMax: number;
  moves: MoveSlot[];
  ot: string;
  otGender: number;
  tid: number;
  sid: number;
  mine: boolean;
  pid: string;
  met: string;
  metLevel: number;
  /** Undefined for hack games (not checked) */
  legal?: boolean | null;
  notes: string[];
  canDelete: boolean;
  sprite?: string;
}

export interface EmptyDetail {
  slot: Slot;
  empty: true;
  boxName?: string;
  /** There is a Pokémon here, but the ROM is needed to recognize it */
  needsRom?: boolean;
}

export interface BagItem {
  id: number;
  name: string;
  count: number;
  max: number;
  sprite?: string;
}

export interface Pouch {
  type: number;
  name: string;
  capacity: number;
  maxCount: number;
  items: BagItem[];
  allowed: number[];
}

export interface Trainer {
  game: string;
  name: string;
  canRename: boolean;
  maxNameLength: number;
  gender: number;
  tid: number;
  sid: number;
  money: number;
  maxMoney: number;
  coins?: number;
  maxCoins: number;
  bp?: number;
  maxBp: number;
  hours: number;
  minutes: number;
  seconds: number;
}

export type SaveResult =
  | { status: "confirm"; kind: "changed"; message: string }
  | { status: "saved"; path: string; backup?: string };

/** A text in both UI languages (the Rust layer doesn't know the UI language). */
export interface BiText {
  zh: string;
  en: string;
}

/** A save an emulator has used (from the Rust layer). */
export interface FoundSave {
  path: string;
  emulator: string;
}

export interface EmulatorStatus {
  /** Name of the emulator, e.g. DeSmuME or mGBA */
  name?: string;
  running: boolean;
  holdsThisSave: boolean;
  busy: boolean;
  playingThisSave: boolean;
  /** How to close the game in this emulator, as a clause that fits "…, but {closeGame} before saving" */
  closeGame?: BiText;
  /** Extra advice for when the game is reopened */
  afterReopen?: BiText;
}

// ───────── Calls ─────────

export class RpcError extends Error {}

let onDirty: (dirty: boolean) => void = () => {};
export function setDirtyListener(fn: (dirty: boolean) => void) {
  onDirty = fn;
}

interface RpcResponse<T> {
  result?: T;
  error?: { message: string };
  dirty?: boolean;
}

export async function rpc<T = unknown>(method: string, params: Record<string, unknown> = {}): Promise<T> {
  let r: RpcResponse<T>;
  try {
    r = await invoke<RpcResponse<T>>("rpc", { method, params });
  } catch (e) {
    throw new RpcError(translateBridgeError(String(e)));
  }
  if (typeof r.dirty === "boolean") onDirty(r.dirty);
  if (r.error) throw new RpcError(r.error.message);
  return r.result as T;
}

/** The few Rust-layer errors are written in English (changing Rust restarts the app); the Chinese UI translates them here. */
function translateBridgeError(msg: string): string {
  if (getLang() !== "zh") return msg;
  const known: [string, string][] = [
    ["The backend process exited unexpectedly", "后台进程意外退出了"],
    ["The backend process did not respond", "后台进程没有回应"],
    ["Failed to start the backend process: ", "后台进程启动失败："],
    ["Cannot find the backend process: ", "找不到后台进程："],
    ["Failed to send the request: ", "发不出请求："],
    ["Cannot find the program folder", "找不到程序目录"],
  ];
  for (const [en, zh] of known) if (msg.startsWith(en)) return zh + msg.slice(en.length);
  return msg;
}

export const assetUrl = (path?: string) => (path ? convertFileSrc(path) : undefined);

export const sameSlot = (a?: Slot | null, b?: Slot | null) =>
  !!a && !!b && a.party === b.party && a.index === b.index && (a.party || a.box === b.box);

export const slotKey = (s: Slot) => (s.party ? `p${s.index}` : `b${s.box}-${s.index}`);
