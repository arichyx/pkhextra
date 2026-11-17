import iconUrl from "@/assets/app-icon.svg";
import { cn } from "@/lib/utils";

/** 应用标志：和程序图标同一张图（assets/app-icon.svg，原创图形）。 */
export function BrandMark({ size = 32, className }: { size?: number; className?: string }) {
  return (
    <img
      src={iconUrl}
      width={size}
      height={size}
      alt=""
      draggable={false}
      className={cn("shrink-0 select-none", className)}
    />
  );
}
