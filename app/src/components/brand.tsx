import iconUrl from "@/assets/app-icon.svg";
import { cn } from "@/lib/utils";

/** The app mark: the same image as the app icon (assets/app-icon.svg, original artwork). */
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
