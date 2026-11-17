import { getLang } from "./i18n";

// 属性颜色（按 PKHeX 的属性编号：一般 0 … 妖精 17）
const TYPE_COLORS = [
  "#a8a8a0", // 一般
  "#e8823a", // 格斗
  "#8fb7ee", // 飞行
  "#a35bd0", // 毒
  "#c08a4a", // 地面
  "#b9ae7e", // 岩石
  "#9db62a", // 虫
  "#7d5fa6", // 幽灵
  "#6fa8bf", // 钢
  "#f0533f", // 火
  "#3f8ff0", // 水
  "#4fb64a", // 草
  "#f5c62d", // 电
  "#f0608c", // 超能力
  "#56cfe6", // 冰
  "#6574e8", // 龙
  "#6b5a5c", // 恶
  "#ee86e6", // 妖精
  "#6aa596", // ???
];

export const typeColor = (type: number | undefined) =>
  type === undefined || type < 0 ? "#7a7f95" : (TYPE_COLORS[type] ?? "#7a7f95");

// 能力值显示顺序：HP 攻击 防御 特攻 特防 速度
export const statNames = () =>
  getLang() === "en" ? ["HP", "Attack", "Defense", "Sp. Atk", "Sp. Def", "Speed"] : ["HP", "攻击", "防御", "特攻", "特防", "速度"];

// PKHeX 的性格表顺序是 攻击 防御 速度 特攻 特防 → 映射到上面的显示下标
const NATURE_TO_DISPLAY = [1, 2, 5, 3, 4];
export const natureStat = (i: number) => (i < 0 ? -1 : NATURE_TO_DISPLAY[i]);

export const GENDER_SYMBOL = ["♂", "♀", ""];

export { fmt } from "./i18n";

/**
 * 格子和标题里显示的名字。没起昵称时存档里存的是游戏语言的默认名（中文游戏就是中文），
 * 英文界面下改用英文种类名；起了昵称的照原样显示。
 */
export function shownName(p: { nickname: string; nicknamed: boolean; egg: boolean }, species: string): string {
  if (getLang() === "en" && (p.egg || !p.nicknamed)) return p.egg ? "Egg" : species;
  return p.nickname || species;
}
