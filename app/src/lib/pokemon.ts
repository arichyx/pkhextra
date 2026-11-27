import { getLang } from "./i18n";

// Type colors (by PKHeX type ID: Normal 0 … Fairy 17)
const TYPE_COLORS = [
    "#a8a8a0", // Normal
    "#e8823a", // Fighting
    "#8fb7ee", // Flying
    "#a35bd0", // Poison
    "#c08a4a", // Ground
    "#b9ae7e", // Rock
    "#9db62a", // Bug
    "#7d5fa6", // Ghost
    "#6fa8bf", // Steel
    "#f0533f", // Fire
    "#3f8ff0", // Water
    "#4fb64a", // Grass
    "#f5c62d", // Electric
    "#f0608c", // Psychic
    "#56cfe6", // Ice
    "#6574e8", // Dragon
    "#6b5a5c", // Dark
    "#ee86e6", // Fairy
  "#6aa596", // ???
];

export const typeColor = (type: number | undefined) =>
  type === undefined || type < 0 ? "#7a7f95" : (TYPE_COLORS[type] ?? "#7a7f95");

// Stat display order: HP Attack Defense Sp. Atk Sp. Def Speed
export const statNames = () =>
  getLang() === "en" ? ["HP", "Attack", "Defense", "Sp. Atk", "Sp. Def", "Speed"] : ["HP", "攻击", "防御", "特攻", "特防", "速度"];

// PKHeX's nature table order is Attack Defense Speed Sp. Atk Sp. Def → mapped to the display indices above
const NATURE_TO_DISPLAY = [1, 2, 5, 3, 4];
export const natureStat = (i: number) => (i < 0 ? -1 : NATURE_TO_DISPLAY[i]);

export const GENDER_SYMBOL = ["♂", "♀", ""];

export { fmt } from "./i18n";

/**
 * The name shown in slots and titles. Without a nickname the save stores the default name in the game's language (Chinese for a Chinese game),
 * so the English UI uses the English species name instead; nicknamed ones are shown as is.
 */
export function shownName(p: { nickname: string; nicknamed: boolean; egg: boolean }, species: string): string {
  if (getLang() === "en" && (p.egg || !p.nicknamed)) return p.egg ? "Egg" : species;
  return p.nickname || species;
}
