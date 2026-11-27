import { useState } from "react";
import { t } from "@/lib/i18n";
import { cn } from "@/lib/utils";
import { assetUrl } from "@/lib/api";
import { typeColor } from "@/lib/pokemon";
import { SparklesIcon } from "lucide-react";

interface Props {
  name: string;
  types: number[];
  sprite?: string;
  shiny?: boolean;
  egg?: boolean;
  /** Side length of the square (px) */
  size: number;
  className?: string;
  /** Don't draw the background square, only the image/text (used in large cards) */
  bare?: boolean;
}

/**
 * Pokémon avatar. Prefers the bundled PKHeX sprite,
 * otherwise shows a "letter mark" colored by type (the first character of the species name).
 */
export function PokemonArt({ name, types, sprite, shiny, egg, size, className, bare }: Props) {
  const [broken, setBroken] = useState<string | null>(null);
  const url = sprite && broken !== sprite ? assetUrl(sprite) : undefined;
  const c1 = egg ? "#e9dfc4" : typeColor(types[0]);
  const c2 = egg ? "#b9a77a" : typeColor(types[1] ?? types[0]);
  const glyph = egg ? t("蛋", "E") : Array.from(name)[0] ?? "?";

  return (
    <div
      className={cn("relative isolate flex shrink-0 items-center justify-center", !bare && "overflow-hidden rounded-[28%]", className)}
      style={{
        width: size,
        height: size,
        background: bare
          ? undefined
          : `radial-gradient(120% 90% at 30% 15%, color-mix(in oklch, ${c1} 55%, transparent), transparent 70%),
             linear-gradient(145deg, color-mix(in oklch, ${c1} 42%, #12141c) 0%, color-mix(in oklch, ${c2} 36%, #0e1017) 100%)`,
        boxShadow: bare
          ? undefined
          : `inset 0 1px 0 0 rgb(255 255 255 / 0.18), inset 0 0 0 1px color-mix(in oklch, ${c1} 45%, transparent)`,
      }}
    >
      {!bare && (
        // A faint set of concentric circles as the texture
        <div
          className="pointer-events-none absolute inset-0 -z-10 opacity-50"
          style={{
            background: `repeating-radial-gradient(circle at 78% 82%, transparent 0 ${size * 0.11}px, rgb(255 255 255 / 0.05) ${size * 0.11}px ${size * 0.11 + 1}px)`,
          }}
        />
      )}
      {url ? (
        <img
          src={url}
          alt={name}
          draggable={false}
          onError={() => setBroken(sprite!)}
          className="pixelated pointer-events-none max-h-full max-w-full object-contain drop-shadow-[0_4px_6px_rgb(0_0_0/0.45)]"
          style={{ width: size * 1.05, height: size * 1.05 }}
        />
      ) : (
        <span
          className="font-semibold leading-none text-white/95"
          style={{
            fontSize: size * 0.46,
            textShadow: `0 2px 10px color-mix(in oklch, ${c1} 70%, black), 0 1px 0 rgb(0 0 0 / 0.35)`,
          }}
        >
          {glyph}
        </span>
      )}
      {shiny && !egg && (
        <SparklesIcon
          className="absolute top-[8%] right-[8%] text-amber-200 drop-shadow-[0_0_6px_rgb(253_230_138/0.9)]"
          style={{ width: Math.max(10, size * 0.22), height: Math.max(10, size * 0.22) }}
        />
      )}
    </div>
  );
}
