import { cn } from "@/lib/utils";

/** 应用标志：渐变圆角方块 + 卡带轮廓（原创图形）。 */
export function BrandMark({ size = 32, className }: { size?: number; className?: string }) {
  return (
    <svg width={size} height={size} viewBox="0 0 64 64" className={cn("shrink-0", className)} aria-hidden>
      <defs>
        <linearGradient id="bm-bg" x1="0" y1="0" x2="1" y2="1">
          <stop offset="0" stopColor="#ff9a76" />
          <stop offset="0.55" stopColor="#f0506e" />
          <stop offset="1" stopColor="#7b4dff" />
        </linearGradient>
        <linearGradient id="bm-gloss" x1="0" y1="0" x2="0" y2="1">
          <stop offset="0" stopColor="#fff" stopOpacity="0.35" />
          <stop offset="0.5" stopColor="#fff" stopOpacity="0" />
        </linearGradient>
      </defs>
      <rect x="2" y="2" width="60" height="60" rx="16" fill="url(#bm-bg)" />
      <rect x="2" y="2" width="60" height="60" rx="16" fill="url(#bm-gloss)" />
      <path d="M20 15h19l7 7v27a3 3 0 0 1-3 3H20a3 3 0 0 1-3-3V18a3 3 0 0 1 3-3z" fill="#fff" fillOpacity="0.95" />
      <rect x="22" y="21" width="17" height="12" rx="2.5" fill="#f0506e" fillOpacity="0.85" />
      <g fill="#ffcf5c">
        <rect x="22" y="44" width="2.6" height="5" rx="1" />
        <rect x="27" y="44" width="2.6" height="5" rx="1" />
        <rect x="32" y="44" width="2.6" height="5" rx="1" />
        <rect x="37" y="44" width="2.6" height="5" rx="1" />
      </g>
    </svg>
  );
}
