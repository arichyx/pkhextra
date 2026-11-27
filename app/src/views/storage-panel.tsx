import { useEffect, useRef, useState } from "react";
import { open as openDialog, save as saveDialog } from "@tauri-apps/plugin-dialog";
import { ChevronLeftIcon, ChevronRightIcon, ClipboardPasteIcon, CopyIcon, DownloadIcon, Trash2Icon, UploadIcon } from "lucide-react";
import { Button } from "@/components/ui/button";
import {
  ContextMenu,
  ContextMenuContent,
  ContextMenuGroup,
  ContextMenuItem,
  ContextMenuSeparator,
  ContextMenuTrigger,
} from "@/components/ui/context-menu";
import { Select, SelectContent, SelectGroup, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select";
import { PokemonArt } from "@/components/pokemon-art";
import { type FilledSummary, type Slot, type Summary, sameSlot, slotKey } from "@/lib/api";
import { useT } from "@/lib/i18n";
import { GENDER_SYMBOL, shownName } from "@/lib/pokemon";
import {
  askDelete,
  copyPokemon,
  exportPokemon,
  importPokemon,
  movePokemon,
  pastePokemon,
  select,
  setBox,
  useApp,
} from "@/lib/store";
import { cn } from "@/lib/utils";

// ───────── Dragging (built with pointer events, not HTML5 drag and drop) ─────────

interface DragState {
  from: Slot;
  pk: FilledSummary;
  x: number;
  y: number;
}

function slotFromPoint(x: number, y: number): Slot | "prev" | "next" | null {
  const el = document.elementFromPoint(x, y)?.closest<HTMLElement>("[data-slot-key],[data-box-nav]");
  if (!el) return null;
  if (el.dataset.boxNav) return el.dataset.boxNav as "prev" | "next";
  return { party: el.dataset.party === "1", box: Number(el.dataset.box), index: Number(el.dataset.index) };
}

function useSlotDrag() {
  const [drag, setDrag] = useState<DragState | null>(null);
  const [over, setOver] = useState<Slot | null>(null);
  const navTimer = useRef<number | null>(null);
  const navDir = useRef<"prev" | "next" | null>(null);

  const clearNav = () => {
    if (navTimer.current) window.clearInterval(navTimer.current);
    navTimer.current = null;
    navDir.current = null;
  };

  const begin = (e: React.PointerEvent, slot: Slot, pk: Summary) => {
    if (e.button !== 0) return;
    const sx = e.clientX;
    const sy = e.clientY;
    let dragging = false;

    const move = (ev: PointerEvent) => {
      if (!dragging) {
        if (pk.empty || Math.hypot(ev.clientX - sx, ev.clientY - sy) < 5) return;
        dragging = true;
        document.body.style.cursor = "grabbing";
      }
      setDrag({ from: slot, pk: pk as FilledSummary, x: ev.clientX, y: ev.clientY });
      const target = slotFromPoint(ev.clientX, ev.clientY);
      if (target === "prev" || target === "next") {
        setOver(null);
        if (navDir.current !== target) {
          clearNav();
          navDir.current = target;
          const step = () => {
            const b = useApp.getState().box;
            void setBox(target === "prev" ? b - 1 : b + 1);
          };
          step();
          navTimer.current = window.setInterval(step, 750);
        }
      } else {
        clearNav();
        setOver(target);
      }
    };

    const up = (ev: PointerEvent) => {
      window.removeEventListener("pointermove", move);
      window.removeEventListener("pointerup", up);
      document.body.style.cursor = "";
      clearNav();
      setDrag(null);
      setOver(null);
      if (!dragging) {
        void select(slot);
        return;
      }
      const target = slotFromPoint(ev.clientX, ev.clientY);
      if (target && target !== "prev" && target !== "next") void movePokemon(slot, target);
    };

    window.addEventListener("pointermove", move);
    window.addEventListener("pointerup", up);
  };

  useEffect(() => clearNav, []);
  return { drag, over, begin };
}

// ───────── Slots ─────────

function SlotMenu({ slot, pk, children }: { slot: Slot; pk: Summary; children: React.ReactNode }) {
  const pkFmt = useApp((s) => s.info?.generation ?? 4);
  const t = useT();
  return (
    <ContextMenu onOpenChange={(o) => o && void select(slot)}>
      <ContextMenuTrigger asChild>{children}</ContextMenuTrigger>
      <ContextMenuContent className="w-44">
        <ContextMenuGroup>
          <ContextMenuItem disabled={pk.empty} onSelect={() => void copyPokemon(slot)}>
            <CopyIcon />
            {t("复制", "Copy")}
          </ContextMenuItem>
          <ContextMenuItem onSelect={() => void pastePokemon(slot)}>
            <ClipboardPasteIcon />
            {t("粘贴到这里", "Paste Here")}
          </ContextMenuItem>
        </ContextMenuGroup>
        <ContextMenuSeparator />
        <ContextMenuGroup>
          <ContextMenuItem
            disabled={pk.empty}
            onSelect={async () => {
              if (pk.empty) return;
              const path = await saveDialog({
                defaultPath: `${shownName(pk, pk.name)}.pk${pkFmt}`,
                filters: [{ name: t("宝可梦数据", "Pokémon data"), extensions: [`pk${pkFmt}`] }],
              });
              if (path) await exportPokemon(path, slot);
            }}
          >
            <UploadIcon />
            {t("导出为文件…", "Export to File…")}
          </ContextMenuItem>
          <ContextMenuItem
            onSelect={async () => {
              const path = await openDialog({ multiple: false, directory: false });
              if (typeof path === "string") await importPokemon(path, slot);
            }}
          >
            <DownloadIcon />
            {t("从文件导入…", "Import from File…")}
          </ContextMenuItem>
        </ContextMenuGroup>
        <ContextMenuSeparator />
        <ContextMenuGroup>
          <ContextMenuItem variant="destructive" disabled={pk.empty} onSelect={() => !pk.empty && askDelete(slot, shownName(pk, pk.name))}>
            <Trash2Icon />
            {t("放生（删除）", "Release (Delete)")}
          </ContextMenuItem>
        </ContextMenuGroup>
      </ContextMenuContent>
    </ContextMenu>
  );
}

function slotData(slot: Slot) {
  return {
    "data-slot-key": slotKey(slot),
    "data-party": slot.party ? "1" : "0",
    "data-box": slot.box,
    "data-index": slot.index,
  };
}

function PartyCard({
  pk,
  selected,
  over,
  dimmed,
  onPointerDown,
}: {
  pk: Summary;
  selected: boolean;
  over: boolean;
  dimmed: boolean;
  onPointerDown: (e: React.PointerEvent) => void;
}) {
  const t = useT();
  return (
    <SlotMenu slot={pk.slot} pk={pk}>
      <button
        type="button"
        {...slotData(pk.slot)}
        onPointerDown={onPointerDown}
        className={cn(
          "group relative flex h-[60px] items-center gap-3 rounded-xl px-2.5 text-left transition-[background,box-shadow,opacity] focus-visible:outline-2 focus-visible:outline-primary/50",
          pk.empty
            ? "border border-dashed border-white/8 text-muted-foreground hover:bg-white/3"
            : "surface hover:bg-white/5",
          selected && "bg-primary/10 outline-2 -outline-offset-1 outline-solid outline-primary/85",
          over && "bg-primary/12 outline-2 -outline-offset-1 outline-primary/60 outline-dashed",
          dimmed && "opacity-35",
        )}
      >
        {pk.empty ? (
          <span className="w-full text-center text-xs">{t("空位", "Empty")}</span>
        ) : (
          <>
            <PokemonArt name={pk.name} types={pk.types} sprite={pk.sprite} shiny={pk.shiny} egg={pk.egg} size={42} />
            <div className="flex min-w-0 flex-col gap-0.5">
              <span className="truncate text-[13px] font-medium">
                {shownName(pk, pk.name)}
                {!pk.egg && pk.gender < 2 && (
                  <span className={cn("ml-1 text-xs", pk.gender ? "text-pink-300" : "text-sky-300")}>
                    {GENDER_SYMBOL[pk.gender]}
                  </span>
                )}
              </span>
              <span className="tabular text-[11px] text-muted-foreground">
                {pk.egg ? t("还没孵化", "Not hatched") : `Lv. ${pk.level}`}
                {pk.heldItemName && <span className="ml-1.5 text-muted-foreground/70">· {pk.heldItemName}</span>}
              </span>
            </div>
          </>
        )}
      </button>
    </SlotMenu>
  );
}

function BoxCell({
  pk,
  selected,
  over,
  dimmed,
  onPointerDown,
}: {
  pk: Summary;
  selected: boolean;
  over: boolean;
  dimmed: boolean;
  onPointerDown: (e: React.PointerEvent) => void;
}) {
  const t = useT();
  return (
    <SlotMenu slot={pk.slot} pk={pk}>
      <button
        type="button"
        {...slotData(pk.slot)}
        onPointerDown={onPointerDown}
        title={pk.empty ? undefined : `${shownName(pk, pk.name)} · Lv.${pk.level}`}
        className={cn(
          "relative flex aspect-square items-center justify-center rounded-xl transition-[background,box-shadow,opacity,transform] focus-visible:outline-2 focus-visible:outline-primary/50",
          pk.empty ? "bg-black/18 shadow-[inset_0_1px_2px_rgb(0_0_0/0.35)] hover:bg-white/4" : "hover:scale-[1.04]",
          selected && "outline-2 outline-offset-2 outline-solid outline-primary",
          over && "bg-primary/15 outline-2 outline-offset-1 outline-primary/60 outline-dashed",
          dimmed && "opacity-30",
        )}
      >
        {!pk.empty && (
          <>
            <PokemonArt name={pk.name} types={pk.types} sprite={pk.sprite} shiny={pk.shiny} egg={pk.egg} size={52} />
            <span className="tabular absolute right-1 bottom-0.5 rounded-md bg-black/55 px-1 text-[10px] leading-4 font-medium text-white/85">
              {pk.egg ? t("蛋", "Egg") : pk.level}
            </span>
          </>
        )}
      </button>
    </SlotMenu>
  );
}

// ───────── Panel ─────────

export function StoragePanel() {
  const storage = useApp((s) => s.storage);
  const info = useApp((s) => s.info);
  const selected = useApp((s) => s.selected);
  const { drag, over, begin } = useSlotDrag();
  const t = useT();

  if (!storage || !info) return null;

  const cell = (pk: Summary) => ({
    pk,
    selected: sameSlot(selected, pk.slot) && !drag,
    over: sameSlot(over, pk.slot) && !sameSlot(drag?.from, pk.slot),
    dimmed: sameSlot(drag?.from, pk.slot),
    onPointerDown: (e: React.PointerEvent) => begin(e, pk.slot, pk),
  });

  return (
    <div className="flex w-[452px] shrink-0 flex-col gap-6 overflow-y-auto px-6 pt-1 pb-6 *:shrink-0">
      <section className="flex flex-col gap-3">
        <div className="flex items-baseline justify-between">
          <h2 className="text-[13px] font-semibold tracking-wide text-foreground/90">{t("队伍", "Party")}</h2>
          <span className="tabular text-xs text-muted-foreground">{storage.partyCount} / 6</span>
        </div>
        <div className="grid grid-cols-2 gap-2">
          {storage.party.map((pk) => (
            <PartyCard key={slotKey(pk.slot)} {...cell(pk)} />
          ))}
        </div>
      </section>

      <section className="flex flex-col gap-3">
        <div className="flex items-center gap-1.5">
          <Button data-box-nav="prev" variant="ghost" size="icon-sm" onClick={() => void setBox(storage.box - 1)} aria-label={t("上一个盒子", "Previous box")}>
            <ChevronLeftIcon />
          </Button>
          <Select value={String(storage.box)} onValueChange={(v) => void setBox(Number(v))}>
            <SelectTrigger size="sm" className="flex-1 justify-center gap-2 border-none bg-transparent font-semibold shadow-none hover:bg-white/5 dark:bg-transparent">
              <SelectValue>{storage.boxName}</SelectValue>
              <span className="tabular font-mono text-xs font-normal text-muted-foreground">
                {storage.box + 1}/{info.boxCount}
              </span>
            </SelectTrigger>
            <SelectContent position="popper" className="max-h-80">
              <SelectGroup>
                {info.boxNames.map((n, i) => (
                  <SelectItem key={i} value={String(i)}>
                    <span className="tabular w-6 text-muted-foreground">{i + 1}</span>
                    {n}
                  </SelectItem>
                ))}
              </SelectGroup>
            </SelectContent>
          </Select>
          <Button data-box-nav="next" variant="ghost" size="icon-sm" onClick={() => void setBox(storage.box + 1)} aria-label={t("下一个盒子", "Next box")}>
            <ChevronRightIcon />
          </Button>
        </div>
        <div className="surface grid grid-cols-6 gap-1.5 rounded-2xl p-2.5">
          {storage.slots.map((pk) => (
            <BoxCell key={slotKey(pk.slot)} {...cell(pk)} />
          ))}
        </div>
        <p className="text-center text-[11px] text-muted-foreground/70">
          {t(
            "拖动可以移动或交换位置 · 拖到箭头上可以换盒子 · 右键有更多操作",
            "Drag to move or swap · Drop on an arrow to change boxes · Right-click for more",
          )}
        </p>
      </section>

      {drag && (
        <div className="pointer-events-none fixed z-50" style={{ left: drag.x - 30, top: drag.y - 30 }}>
          <PokemonArt
            name={drag.pk.name}
            types={drag.pk.types}
            sprite={drag.pk.sprite}
            shiny={drag.pk.shiny}
            egg={drag.pk.egg}
            size={60}
            className="scale-110 rotate-[-4deg] shadow-2xl shadow-black/60"
          />
        </div>
      )}
    </div>
  );
}
