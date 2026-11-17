import { useEffect, useMemo, useState } from "react";
import {
  ArrowDownAZIcon,
  Eraser,
  MoreHorizontalIcon,
  PackageIcon,
  PackagePlusIcon,
  PlusIcon,
  SlidersHorizontalIcon,
  XIcon,
} from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Card, CardAction, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuGroup,
  DropdownMenuItem,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import { Empty, EmptyDescription, EmptyHeader, EmptyMedia, EmptyTitle } from "@/components/ui/empty";
import { Input } from "@/components/ui/input";
import { Skeleton } from "@/components/ui/skeleton";
import { NumberInput } from "@/components/number-input";
import { SearchSelect } from "@/components/search-select";
import { type BagItem, type Pouch, assetUrl, rpc } from "@/lib/api";
import { useT } from "@/lib/i18n";
import { fail, useApp } from "@/lib/store";
import { cn } from "@/lib/utils";

type PouchResult = { pouch: Pouch; warning?: string };

function ItemIcon({ item }: { item: BagItem }) {
  return (
    <div className="flex size-9 shrink-0 items-center justify-center rounded-lg bg-black/25 shadow-[inset_0_1px_2px_rgb(0_0_0/0.4)]">
      {item.sprite ? (
        <img src={assetUrl(item.sprite)} alt="" className="pixelated size-8" />
      ) : (
        <span className="text-sm font-semibold text-foreground/70">{Array.from(item.name)[0]}</span>
      )}
    </div>
  );
}

export function BagView() {
  const epoch = useApp((s) => s.epoch);
  const items = useApp((s) => s.lists?.items);
  const [pouches, setPouches] = useState<Pouch[] | null>(null);
  const [active, setActive] = useState<number | null>(null);
  const [filter, setFilter] = useState("");
  const [bulkCount, setBulkCount] = useState(99);
  const t = useT();

  useEffect(() => {
    rpc<Pouch[]>("bag")
      .then((p) => {
        setPouches(p);
        setActive((a) => (a !== null && p.some((x) => x.type === a) ? a : (p[0]?.type ?? null)));
      })
      .catch(fail);
  }, [epoch]);

  const pouch = pouches?.find((p) => p.type === active);
  const allowedOptions = useMemo(() => {
    if (!pouch || !items) return [];
    const allowed = new Set(pouch.allowed);
    return items.filter((o) => o.v !== 0 && allowed.has(o.v));
  }, [pouch, items]);

  if (!pouches) return <Skeleton className="m-6 h-96 rounded-3xl" />;

  const replace = (r: PouchResult) => {
    setPouches((ps) => ps?.map((p) => (p.type === r.pouch.type ? r.pouch : p)) ?? null);
    if (r.warning) toast.warning(r.warning);
  };

  const commit = async (list: { id: number; count: number }[]) => {
    if (!pouch) return;
    try {
      replace(await rpc<PouchResult>("setPouch", { type: pouch.type, items: list }));
    } catch (e) {
      fail(e);
    }
  };

  const action = async (name: string, count?: number) => {
    if (!pouch) return;
    try {
      replace(await rpc<PouchResult>("pouchAction", { type: pouch.type, action: name, count: count ?? -1 }));
    } catch (e) {
      fail(e);
    }
  };

  const list = pouch?.items.map((i) => ({ id: i.id, count: i.count })) ?? [];
  const shown = pouch?.items
    .map((it, i) => ({ it, i }))
    .filter(({ it }) => !filter || it.name.includes(filter.trim()));

  return (
    <div className="flex min-h-0 flex-1 gap-6 px-6 pb-6">
      <nav className="flex w-52 shrink-0 flex-col gap-1">
        {pouches.map((p) => (
          <button
            type="button"
            key={p.type}
            onClick={() => setActive(p.type)}
            className={cn(
              "flex items-center justify-between rounded-xl px-3 py-2.5 text-left text-sm transition-colors",
              p.type === active ? "surface text-foreground" : "text-muted-foreground hover:bg-white/4 hover:text-foreground",
            )}
          >
            <span className="font-medium">{p.name}</span>
            <span className="tabular font-mono text-xs opacity-70">
              {p.items.length}/{p.capacity}
            </span>
          </button>
        ))}
      </nav>

      {pouch && (
        <Card className="min-h-0 flex-1">
          <CardHeader className="border-b">
            <CardTitle className="text-lg">{pouch.name}</CardTitle>
            <CardDescription>
              {t(
                `${pouch.items.length} 种，最多 ${pouch.capacity} 种 · 每种最多 ${pouch.maxCount} 个`,
                `${pouch.items.length} ${pouch.items.length === 1 ? "kind" : "kinds"}, up to ${pouch.capacity} · up to ${pouch.maxCount} each`,
              )}
            </CardDescription>
            <CardAction className="flex items-center gap-2">
              <Input
                placeholder={t("筛选…", "Filter…")}
                value={filter}
                onChange={(e) => setFilter(e.target.value)}
                className="h-8 w-36"
              />
              <SearchSelect
                className="h-8 w-40"
                width={280}
                options={allowedOptions}
                value={0}
                placeholder={t("添加道具…", "Add item…")}
                searchPlaceholder={t("搜索可以放进这个口袋的道具…", "Search items that fit this pocket…")}
                renderValue={() => (
                  <span className="flex items-center gap-1.5 text-foreground">
                    <PlusIcon className="size-4" />
                    {t("添加道具", "Add Item")}
                  </span>
                )}
                onChange={(id) => {
                  if (list.some((x) => x.id === id)) {
                    toast(t("口袋里已经有了", "Already in this pocket"));
                    return;
                  }
                  void commit([...list, { id, count: 1 }]);
                }}
              />
              <DropdownMenu>
                <DropdownMenuTrigger asChild>
                  <Button variant="outline" size="icon-sm" aria-label={t("更多操作", "More actions")}>
                    <MoreHorizontalIcon />
                  </Button>
                </DropdownMenuTrigger>
                <DropdownMenuContent align="end" className="w-60">
                  <DropdownMenuGroup>
                    <DropdownMenuItem onSelect={() => void action("giveAll", bulkCount)}>
                      <PackagePlusIcon />
                      {t(`放入全部道具（每种 ${bulkCount} 个）`, `Add All Items (${bulkCount} each)`)}
                    </DropdownMenuItem>
                    <DropdownMenuItem onSelect={() => void action("setAll", bulkCount)}>
                      <SlidersHorizontalIcon />
                      {t(`现有道具都改成 ${bulkCount} 个`, `Set All Counts to ${bulkCount}`)}
                    </DropdownMenuItem>
                    <DropdownMenuItem onSelect={() => void action("sort")}>
                      <ArrowDownAZIcon />
                      {t("按名字排序", "Sort by Name")}
                    </DropdownMenuItem>
                  </DropdownMenuGroup>
                  <DropdownMenuSeparator />
                  <div className="flex items-center gap-2 px-2 py-1.5 text-xs text-muted-foreground">
                    {t("批量数量", "Bulk count")}
                    <NumberInput
                      className="h-7 w-20"
                      min={1}
                      max={pouch.maxCount}
                      value={Math.min(bulkCount, pouch.maxCount)}
                      onCommit={setBulkCount}
                      onKeyDownCapture={(e) => e.stopPropagation()}
                    />
                  </div>
                  <DropdownMenuSeparator />
                  <DropdownMenuGroup>
                    <DropdownMenuItem variant="destructive" onSelect={() => void action("clear")}>
                      <Eraser />
                      {t("清空这个口袋", "Empty This Pocket")}
                    </DropdownMenuItem>
                  </DropdownMenuGroup>
                </DropdownMenuContent>
              </DropdownMenu>
            </CardAction>
          </CardHeader>
          <CardContent className="min-h-0 flex-1 overflow-y-auto">
            {pouch.items.length === 0 ? (
              <Empty className="py-16">
                <EmptyHeader>
                  <EmptyMedia variant="icon">
                    <PackageIcon />
                  </EmptyMedia>
                  <EmptyTitle>{t("口袋是空的", "This pocket is empty")}</EmptyTitle>
                  <EmptyDescription>
                    {t("点右上角“添加道具”，或者在“…”里一次放入全部道具。", "Use Add Item at the top right, or add every item at once from the “…” menu.")}
                  </EmptyDescription>
                </EmptyHeader>
              </Empty>
            ) : (
              <div className="grid grid-cols-[repeat(auto-fill,minmax(300px,1fr))] gap-2">
                {shown?.map(({ it, i }) => (
                  <div
                    key={`${it.id}-${i}`}
                    className="group flex items-center gap-3 rounded-xl border border-white/6 bg-white/[0.025] py-1.5 pr-1.5 pl-2 transition-colors hover:bg-white/5"
                  >
                    <ItemIcon item={it} />
                    <span className="min-w-0 flex-1 truncate text-sm">{it.name}</span>
                    <span className="text-xs text-muted-foreground">×</span>
                    <NumberInput
                      className="h-8 w-16 text-right"
                      min={1}
                      max={it.max}
                      value={it.count}
                      onCommit={(v) => void commit(list.map((x, j) => (j === i ? { ...x, count: v } : x)))}
                    />
                    <Button
                      variant="ghost"
                      size="icon-sm"
                      className="opacity-0 group-hover:opacity-100"
                      aria-label={t("移除", "Remove")}
                      onClick={() => void commit(list.filter((_, j) => j !== i))}
                    >
                      <XIcon />
                    </Button>
                  </div>
                ))}
              </div>
            )}
          </CardContent>
        </Card>
      )}
    </div>
  );
}
