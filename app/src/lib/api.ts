import { convertFileSrc, invoke } from "@tauri-apps/api/core";
import { getLang } from "./i18n";

// ───────── 后台进程（C# / PKHeX.Core）返回的数据 ─────────

export type Slot = { party: boolean; box: number; index: number };

export interface SaveListItem {
  path: string;
  name: string;
  modified: string;
  game?: string;
  trainer?: string;
  time?: string;
  /** 在哪个模拟器里找到的（最近打开的没有） */
  emulator?: string;
  /** 最近在这里打开过 */
  recent?: boolean;
}

export interface AppSettings {
  spriteRoot?: string;
  spriteDir?: string;
  backupFolder: string;
  /** 每个存档保留最近几份备份 */
  keepBackups: number;
  /** 界面语言；还没选过是 null */
  language?: "zh" | "en" | null;
}

/** 三代改版：ROM 里改过的一个特性 */
export interface RomEdit {
  species: number;
  speciesName: string;
  /** 第几个特性（1 或 2） */
  slot: number;
  fromName: string;
  toName: string;
  /** 存档里正在用这个特性的数量 */
  inUse: number;
}

export interface SaveInfo {
  path: string;
  fileName: string;
  game: string;
  baseGame: string;
  generation: number;
  trainer: string;
  /** 三代改版：数据来自这个 ROM */
  rom?: { name: string; path: string };
  /** 三代改版但还没有 ROM，不能改宝可梦 */
  needsRom: boolean;
  /** 能不能做合法性检查（改版游戏不能） */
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
  /** 另一个名字（改版用民间译名时，这里是官方译名），搜索时也能搜到 */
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
  /** 四代起可以改成任意特性 */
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
  /** 能改成任意特性（四代起） */
  abilityFree: boolean;
  /** 三代改版：换成本种类没有的特性要改 ROM */
  abilityRom?: boolean;
  /** 现在的特性不是这个种类本来的 */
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
  /** 改版游戏不检查，是 undefined */
  legal?: boolean | null;
  notes: string[];
  canDelete: boolean;
  sprite?: string;
}

export interface EmptyDetail {
  slot: Slot;
  empty: true;
  boxName?: string;
  /** 这里其实有宝可梦，但要 ROM 才认得出来 */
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
  | { status: "confirm"; message: string }
  | { status: "saved"; path: string; backup?: string; reloadHint: boolean };

export interface EmulatorStatus {
  /** DeSmuME 或 mGBA */
  name?: string;
  running: boolean;
  holdsThisSave: boolean;
  busy: boolean;
  playingThisSave: boolean;
}

// ───────── 调用 ─────────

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

/** Rust 那层的几句错误是中文写死的（改 Rust 要重启程序），英文界面在这里翻一下。 */
function translateBridgeError(msg: string): string {
  if (getLang() !== "en") return msg;
  const known: [string, string][] = [
    ["后台进程意外退出了", "The backend process exited unexpectedly"],
    ["后台进程没有回应", "The backend process did not respond"],
    ["后台进程启动失败：", "Could not start the backend process: "],
    ["找不到后台进程：", "Backend process not found: "],
    ["发不出请求：", "Could not send the request: "],
    ["找不到程序目录", "Could not find the program folder"],
  ];
  for (const [zh, en] of known) if (msg.startsWith(zh)) return en + msg.slice(zh.length);
  return msg;
}

export const assetUrl = (path?: string) => (path ? convertFileSrc(path) : undefined);

export const sameSlot = (a?: Slot | null, b?: Slot | null) =>
  !!a && !!b && a.party === b.party && a.index === b.index && (a.party || a.box === b.box);

export const slotKey = (s: Slot) => (s.party ? `p${s.index}` : `b${s.box}-${s.index}`);
