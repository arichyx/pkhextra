import { useEffect, useMemo, useState } from "react";
import { open as openDialog, save as saveDialog } from "@tauri-apps/plugin-dialog";
import {
  ArrowDownIcon,
  ArrowUpIcon,
  BadgeCheckIcon,
  ClipboardPasteIcon,
  CopyIcon,
  DownloadIcon,
  InfoIcon,
  RotateCcwIcon,
  ShieldAlertIcon,
  SparklesIcon,
  Trash2Icon,
  UploadIcon,
  UserCheckIcon,
  WandSparklesIcon,
} from "lucide-react";
import { Alert, AlertDescription, AlertTitle } from "@/components/ui/alert";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Empty, EmptyContent, EmptyDescription, EmptyHeader, EmptyMedia, EmptyTitle } from "@/components/ui/empty";
import { Field, FieldDescription, FieldGroup, FieldLabel } from "@/components/ui/field";
import { Progress } from "@/components/ui/progress";
import { Select, SelectContent, SelectGroup, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select";
import { Skeleton } from "@/components/ui/skeleton";
import { Slider } from "@/components/ui/slider";
import { Spinner } from "@/components/ui/spinner";
import { Switch } from "@/components/ui/switch";
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@/components/ui/tabs";
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group";
import { Tooltip, TooltipContent, TooltipTrigger } from "@/components/ui/tooltip";
import { NumberInput, TextCommitInput } from "@/components/number-input";
import { PokemonArt } from "@/components/pokemon-art";
import { SearchSelect } from "@/components/search-select";
import { TypeChip } from "@/components/type-chip";
import { assetUrl, type Detail, type EmptyDetail, rpc } from "@/lib/api";
import { t, useT } from "@/lib/i18n";
import { GENDER_SYMBOL, fmt, natureStat, shownName, statNames, typeColor } from "@/lib/pokemon";
import {
  askDelete,
  copyPokemon,
  createPokemon,
  edit,
  exportPokemon,
  fail,
  importPokemon,
  pastePokemon,
  revertPokemon,
  setRom,
  useApp,
} from "@/lib/store";
import { cn } from "@/lib/utils";

// ───────── Top card ─────────

function IconAction({
  label,
  onClick,
  children,
  destructive,
  disabled,
}: {
  label: string;
  onClick: () => void;
  children: React.ReactNode;
  destructive?: boolean;
  disabled?: boolean;
}) {
  return (
    <Tooltip>
      <TooltipTrigger asChild>
        <Button
          variant={destructive ? "destructive" : "ghost"}
          size="icon-sm"
          onClick={onClick}
          disabled={disabled}
          aria-label={label}
        >
          {children}
        </Button>
      </TooltipTrigger>
      <TooltipContent>{label}</TooltipContent>
    </Tooltip>
  );
}

async function exportCurrent(d: Detail) {
  const path = await saveDialog({
    defaultPath: `${shownName(d, d.speciesName)}.pk${d.format}`,
    filters: [{ name: t("宝可梦数据", "Pokémon data"), extensions: [`pk${d.format}`] }],
  });
  if (path) await exportPokemon(path, d.slot);
}

async function importHere() {
  const path = await openDialog({ multiple: false, directory: false });
  if (typeof path === "string") await importPokemon(path);
}

function Hero({ d }: { d: Detail }) {
  const hackRom = useApp((s) => s.info?.rom);
  const t = useT();
  const c1 = typeColor(d.types[0]);
  const c2 = typeColor(d.types[1] ?? d.types[0]);
  const glyph = d.egg ? t("蛋", "E") : (Array.from(d.speciesName)[0] ?? "");
  return (
    <div
      className="surface relative isolate overflow-hidden rounded-3xl p-5"
      style={{
        background: `radial-gradient(90% 140% at 0% 0%, color-mix(in oklch, ${c1} 26%, transparent), transparent 60%),
                     radial-gradient(70% 120% at 100% 100%, color-mix(in oklch, ${c2} 18%, transparent), transparent 65%),
                     linear-gradient(180deg, rgb(255 255 255 / 0.04), rgb(255 255 255 / 0.01))`,
      }}
    >
      <span
        aria-hidden
        className="pointer-events-none absolute -right-6 -bottom-16 -z-10 text-[220px] leading-none font-black text-white/[0.035]"
      >
        {glyph}
      </span>
      <div className="flex items-start gap-5">
        <PokemonArt
          name={d.speciesName}
          types={d.types}
          sprite={d.sprite}
          shiny={d.shiny}
          egg={d.egg}
          size={112}
          className="shadow-[0_18px_40px_-14px_rgb(0_0_0/0.7)]"
        />
        <div className="flex min-w-0 flex-1 flex-col gap-2 pt-1">
          <div className="flex items-center gap-2 text-xs text-muted-foreground">
            <span>{d.location}</span>
            <span className="opacity-50">·</span>
            <span className="tabular font-mono" title={hackRom ? t("游戏内部编号", "In-game internal number") : undefined}>
              {hackRom ? `#${d.species}` : `No.${String(d.species).padStart(3, "0")}`}
            </span>
          </div>
          <div className="flex items-baseline gap-2">
            <h1 className="truncate text-[26px] leading-tight font-semibold tracking-tight">{shownName(d, d.speciesName)}</h1>
            {!d.egg && d.gender < 2 && (
              <span className={cn("text-xl", d.gender ? "text-pink-300" : "text-sky-300")}>{GENDER_SYMBOL[d.gender]}</span>
            )}
            {d.nicknamed && <span className="truncate text-sm text-muted-foreground">{d.speciesName}</span>}
          </div>
          <div className="flex flex-wrap items-center gap-1.5">
            {d.types.map((ty) => (
              <TypeChip key={ty} type={ty} />
            ))}
            <Badge variant="secondary" className="tabular h-6 rounded-full px-2.5">
              {d.egg ? t("蛋", "Egg") : `Lv. ${d.level}`}
            </Badge>
            {d.shiny && (
              <Badge variant="secondary" className="h-6 gap-1 rounded-full px-2.5 text-amber-200">
                <SparklesIcon data-icon="inline-start" />
                {t("闪光", "Shiny")}
              </Badge>
            )}
            {d.legal == null ? null : d.legal ? (
              <Badge variant="secondary" className="h-6 gap-1 rounded-full px-2.5 text-success">
                <BadgeCheckIcon data-icon="inline-start" />
                {t("合法", "Legal")}
              </Badge>
            ) : (
              <Badge variant="secondary" className="h-6 gap-1 rounded-full px-2.5 text-warning">
                <ShieldAlertIcon data-icon="inline-start" />
                {t("合法性有问题", "Legality issues")}
              </Badge>
            )}
          </div>
        </div>
        <div className="flex flex-col items-end gap-3">
          <div className="flex items-center gap-0.5 rounded-xl bg-black/20 p-1 shadow-[inset_0_1px_2px_rgb(0_0_0/0.3)]">
            <IconAction label={t("复制", "Copy")} onClick={() => void copyPokemon(d.slot)}>
              <CopyIcon />
            </IconAction>
            <IconAction label={t("粘贴（覆盖这一只）", "Paste (replaces this one)")} onClick={() => void pastePokemon(d.slot)}>
              <ClipboardPasteIcon />
            </IconAction>
            <IconAction label={t("导出为文件", "Export to File")} onClick={() => void exportCurrent(d)}>
              <UploadIcon />
            </IconAction>
            <IconAction label={t("从文件导入（覆盖这一只）", "Import from File (replaces this one)")} onClick={() => void importHere()}>
              <DownloadIcon />
            </IconAction>
            <IconAction label={t("撤销对这一只的修改", "Undo Changes to This One")} onClick={() => void revertPokemon()}>
              <RotateCcwIcon />
            </IconAction>
            <IconAction
              label={d.canDelete ? t("放生（删除）", "Release (Delete)") : t("队伍里至少要留一只", "The party must keep at least one")}
              disabled={!d.canDelete}
              onClick={() => askDelete(d.slot, shownName(d, d.speciesName))}
            >
              <Trash2Icon />
            </IconAction>
          </div>
          {!d.egg && (
            <Tooltip>
              <TooltipTrigger asChild>
                <Button size="sm" onClick={() => void edit("perfect")}>
                  <WandSparklesIcon data-icon="inline-start" />
                  {t("一键养成", "Max Out")}
                </Button>
              </TooltipTrigger>
              <TooltipContent>{t("个体值全满、升到 100 级、PP 提升加满、亲密度拉满", "Perfect IVs, level 100, max PP Ups, max friendship")}</TooltipContent>
            </Tooltip>
          )}
        </div>
      </div>
    </div>
  );
}

// ───────── Summary ─────────

function SummaryTab({ d }: { d: Detail }) {
  const lists = useApp((s) => s.lists)!;
  const t = useT();
  const nature = lists.natures[d.nature];
  const expSpan = Math.max(1, d.expNext - d.expLevel);
  const expPct = d.level >= 100 ? 100 : Math.min(100, ((d.exp - d.expLevel) / expSpan) * 100);

  return (
    <FieldGroup className="grid grid-cols-2 gap-x-6 gap-y-5">
      <Field>
        <FieldLabel htmlFor="species">{t("种类", "Species")}</FieldLabel>
        <SearchSelect
          id="species"
          options={lists.species}
          value={d.species}
          onChange={(v) => void edit("species", v)}
          searchPlaceholder={t("搜索种类或编号…", "Search species or number…")}
          renderOption={(o) => (
            <>
              <span className="tabular w-9 font-mono text-xs text-muted-foreground">{String(o.v).padStart(3, "0")}</span>
              {o.t}
            </>
          )}
        />
      </Field>
      <Field data-disabled={d.forms.length <= 1 || undefined}>
        <FieldLabel>{t("形态", "Form")}</FieldLabel>
        <Select value={String(d.form)} onValueChange={(v) => void edit("form", Number(v))} disabled={d.forms.length <= 1}>
          <SelectTrigger className="w-full">
            {d.forms.length <= 1 ? <span className="text-muted-foreground">{t("只有一种形态", "Only one form")}</span> : <SelectValue />}
          </SelectTrigger>
          <SelectContent position="popper">
            <SelectGroup>
              {d.forms.map((f, i) => (
                <SelectItem key={i} value={String(i)}>
                  {f}
                </SelectItem>
              ))}
            </SelectGroup>
          </SelectContent>
        </Select>
      </Field>

      <Field>
        <FieldLabel htmlFor="nickname">{t("昵称", "Nickname")}</FieldLabel>
        <div className="flex gap-2">
          <TextCommitInput id="nickname" value={d.nickname} onCommit={(v) => void edit("nickname", v)} />
          <Tooltip>
            <TooltipTrigger asChild>
              <Button variant="outline" size="icon" onClick={() => void edit("resetNickname")} aria-label={t("恢复默认名字", "Reset to default name")}>
                <RotateCcwIcon />
              </Button>
            </TooltipTrigger>
            <TooltipContent>{t("恢复成种类名", "Reset to the species name")}</TooltipContent>
          </Tooltip>
        </div>
      </Field>
      <Field>
        <FieldLabel htmlFor="level">{t("等级", "Level")}</FieldLabel>
        <div className="flex items-center gap-3">
          <NumberInput id="level" className="w-20" min={1} max={100} value={d.level} onCommit={(v) => void edit("level", v)} />
          <div className="flex min-w-0 flex-1 flex-col gap-1.5">
            <Progress value={expPct} className="h-1.5" />
            <span className="tabular text-[11px] text-muted-foreground">
              {t(`经验 ${fmt(d.exp)}`, `EXP ${fmt(d.exp)}`)}
              {d.level < 100 && t(` · 距下一级 ${fmt(Math.max(0, d.expNext - d.exp))}`, ` · ${fmt(Math.max(0, d.expNext - d.exp))} to next level`)}
            </span>
          </div>
        </div>
      </Field>

      <Field>
        <FieldLabel>{t("性格", "Nature")}</FieldLabel>
        <Select value={String(d.nature)} onValueChange={(v) => void edit("nature", Number(v))} disabled={d.nature < 0}>
          <SelectTrigger className="w-full">
            <SelectValue>
              {nature && (
                <span className="flex items-center gap-2">
                  {nature.t}
                  <NatureHint up={nature.up} down={nature.down} />
                </span>
              )}
            </SelectValue>
          </SelectTrigger>
          <SelectContent position="popper" className="max-h-80">
            <SelectGroup>
              {lists.natures.map((n) => (
                <SelectItem key={n.v} value={String(n.v)}>
                  <span className="w-16">{n.t}</span>
                  <NatureHint up={n.up} down={n.down} />
                </SelectItem>
              ))}
            </SelectGroup>
          </SelectContent>
        </Select>
      </Field>
      <Field>
        <FieldLabel>{t("特性", "Ability")}</FieldLabel>
        <AbilityPicker d={d} />
      </Field>

      <Field>
        <FieldLabel>{t("性别", "Gender")}</FieldLabel>
        <ToggleGroup
          type="single"
          variant="outline"
          spacing={0}
          value={String(d.gender)}
          disabled={!d.dualGender}
          onValueChange={(v) => v && void edit("gender", Number(v))}
          className="w-full"
        >
          {d.gender === 2 ? (
            <ToggleGroupItem value="2" className="flex-1">
              {t("无性别", "Genderless")}
            </ToggleGroupItem>
          ) : (
            <>
              <ToggleGroupItem value="0" className="flex-1">
                <span className="text-sky-300">♂</span> {t("公", "Male")}
              </ToggleGroupItem>
              <ToggleGroupItem value="1" className="flex-1">
                <span className="text-pink-300">♀</span> {t("母", "Female")}
              </ToggleGroupItem>
            </>
          )}
        </ToggleGroup>
      </Field>
      <Field orientation="horizontal" className="self-end rounded-lg border px-3 py-2">
        <SparklesIcon className="text-amber-200" />
        <FieldLabel htmlFor="shiny" className="flex-1">
          {t("闪光", "Shiny")}
        </FieldLabel>
        <Switch id="shiny" checked={d.shiny} onCheckedChange={(v) => void edit("shiny", v)} />
      </Field>

      <Field>
        <FieldLabel>{t("携带道具", "Held Item")}</FieldLabel>
        <SearchSelect
          options={lists.items}
          value={d.heldItem}
          onChange={(v) => void edit("heldItem", v)}
          searchPlaceholder={t("搜索道具…", "Search items…")}
          renderValue={(o) => (
            <>
              {d.heldItemSprite && <img src={assetUrl(d.heldItemSprite)} alt="" className="pixelated size-5" />}
              {o && o.v !== 0 ? o.t : <span className="text-muted-foreground">{t("不带道具", "No item")}</span>}
            </>
          )}
        />
      </Field>
      <Field>
        <FieldLabel>{t("精灵球", "Poké Ball")}</FieldLabel>
        <Select value={String(d.ball)} onValueChange={(v) => void edit("ball", Number(v))}>
          <SelectTrigger className="w-full">
            <SelectValue />
          </SelectTrigger>
          <SelectContent position="popper" className="max-h-80">
            <SelectGroup>
              {lists.balls.map((b) => (
                <SelectItem key={b.v} value={String(b.v)}>
                  {b.sprite && <img src={assetUrl(b.sprite)} alt="" className="pixelated size-5" />}
                  {b.t}
                </SelectItem>
              ))}
            </SelectGroup>
          </SelectContent>
        </Select>
      </Field>

      <Field className="col-span-2">
        <div className="flex items-center justify-between">
          <FieldLabel>{d.egg ? t("孵化剩余步数（周期）", "Egg cycles left") : t("亲密度", "Friendship")}</FieldLabel>
          <span className="tabular font-mono text-xs text-muted-foreground">{d.friendship} / 255</span>
        </div>
        <CommitSlider value={d.friendship} max={255} onCommit={(v) => void edit("friendship", v)} />
        {!d.egg && (
          <FieldDescription>
            {t("220 以上算“很亲近”，某些宝可梦靠亲密度进化。", "220 or more counts as very friendly. Some Pokémon evolve by friendship.")}
          </FieldDescription>
        )}
      </Field>
    </FieldGroup>
  );
}

/**
 * From Gen 4 the save stores the ability ID directly, so any ability can be set (the species' own abilities come first).
 * Gen 3: only the species' own abilities can be chosen.
 */
function AbilityPicker({ d }: { d: Detail }) {
  const all = useApp((s) => s.lists?.abilities);
  const t = useT();
  const own = useMemo(() => new Map(d.abilities.map((a) => [a.name, a.hidden] as const)), [d.abilities]);
  const options = useMemo(() => {
    if (!all) return [];
    const mine = d.abilities
      .map((a) => all.find((o) => o.t === a.name))
      .filter((o, i, arr): o is NonNullable<typeof o> => !!o && arr.indexOf(o) === i);
    return [...mine, ...all.filter((o) => !mine.includes(o))];
  }, [all, d.abilities]);

  const pick = (v: number) => {
    if (v === d.abilityId) return;
    const o = options.find((x) => x.v === v);
    // Gen 3 hacks: the save only has "which ability slot"; switching to an ability the species doesn't have means editing the ROM, so ask first
    if (d.abilityRom && o && !own.has(o.t)) {
      const first = d.abilities.find((a) => a.index === 0)?.name;
      const second = d.abilities.find((a) => a.index === 1 && a.name !== first)?.name ?? null;
      useApp.setState({
        romAbilityAsk: { slot: d.slot, ability: v, abilityName: o.t, speciesName: d.speciesName, replaced: second },
      });
      return;
    }
    void edit("abilityId", v);
  };

  if (d.abilityFree && options.length > 0)
    return (
      <SearchSelect
        options={options}
        value={d.abilityId}
        onChange={pick}
        searchPlaceholder={t("搜索特性…", "Search abilities…")}
        width={280}
        renderOption={(o) => (
          <span className="flex w-full items-center justify-between gap-2">
            {o.t}
            {own.has(o.t) ? (
              <span className="text-[10px] text-muted-foreground">{own.get(o.t) ? t("本来的梦特性", "Own hidden ability") : t("本来就有", "Own ability")}</span>
            ) : (
              d.abilityRom && <span className="text-[10px] text-muted-foreground/60">{t("要改 ROM", "Needs ROM edit")}</span>
            )}
          </span>
        )}
        renderValue={(o) => (
          <>
            {o?.t ?? d.abilityName ?? "—"}
            {d.abilityCustom && (
              <span className="rounded bg-warning/15 px-1.5 text-[10px] text-warning" title={t("进化后游戏会按种类重新分配特性", "Evolving makes the game reassign the ability by species")}>
                {t("改过", "Changed")}
              </span>
            )}
          </>
        )}
      />
    );
  return <OwnAbilityPicker d={d} />;
}

/** Choose only among the species' abilities. If both abilities have the same name (common in Gen 3 and 4), show only one so it doesn't look like there is a choice. */
function OwnAbilityPicker({ d }: { d: Detail }) {
  const choices = d.abilities.filter((a, i, all) => all.findIndex((b) => b.name === a.name && b.hidden === a.hidden) === i);
  const current = d.abilities.find((a) => a.index === d.abilityIndex);
  const currentKey = current ? `${current.name}|${current.hidden}` : "";
  const t = useT();
  if (choices.length <= 1)
    return (
      <div className="flex h-9 items-center gap-2 rounded-lg border bg-black/10 px-3 text-sm">
        {d.abilityName ?? current?.name ?? "—"}
        <span className="text-xs text-muted-foreground">{t("（这个种类只有这一个特性）", "(this species has only this ability)")}</span>
      </div>
    );
  return (
    <ToggleGroup
      type="single"
      variant="outline"
      spacing={0}
      value={currentKey}
      onValueChange={(v) => {
        const a = choices.find((c) => `${c.name}|${c.hidden}` === v);
        if (a) void edit("ability", a.index);
      }}
      className="w-full"
    >
      {choices.map((a) => (
        <ToggleGroupItem key={a.index} value={`${a.name}|${a.hidden}`} className="flex-1">
          {a.name}
          {a.hidden && <span className="text-[10px] text-muted-foreground">{t("梦", "Hidden")}</span>}
        </ToggleGroupItem>
      ))}
    </ToggleGroup>
  );
}

function NatureHint({ up, down }: { up: number; down: number }) {
  const t = useT();
  const names = statNames();
  if (up < 0) return <span className="text-xs text-muted-foreground">{t("无修正", "Neutral")}</span>;
  return (
    <span className="flex items-center gap-1.5 text-xs">
      <span className="text-rose-300">+{names[natureStat(up)]}</span>
      <span className="text-sky-300">−{names[natureStat(down)]}</span>
    </span>
  );
}

function CommitSlider({
  value,
  max,
  onCommit,
  className,
}: {
  value: number;
  max: number;
  onCommit: (v: number) => void;
  className?: string;
}) {
  const [local, setLocal] = useState(value);
  useEffect(() => setLocal(value), [value]);
  return (
    <Slider
      className={className}
      min={0}
      max={max}
      step={1}
      value={[local]}
      onValueChange={([v]) => setLocal(v)}
      onValueCommit={([v]) => v !== value && onCommit(v)}
    />
  );
}

// ───────── Stats ─────────

function StatsTab({ d }: { d: Detail }) {
  const lists = useApp((s) => s.lists)!;
  const nature = lists.natures[d.nature];
  const up = nature ? natureStat(nature.up) : -1;
  const down = nature ? natureStat(nature.down) : -1;
  const evPct = d.evMax > 0 ? Math.min(100, (d.evTotal / d.evMax) * 100) : 0;
  const t = useT();

  return (
    <div className="flex flex-col gap-4">
      <div className="grid grid-cols-[76px_44px_1fr_1fr_150px] items-center gap-x-4 gap-y-3">
        <span className="text-[11px] text-muted-foreground">{t("能力", "Stat")}</span>
        <span className="text-right text-[11px] text-muted-foreground">{t("种族值", "Base")}</span>
        <span className="text-[11px] text-muted-foreground">{t(`个体值（0–${d.maxIV}）`, `IVs (0–${d.maxIV})`)}</span>
        <span className="text-[11px] text-muted-foreground">{t(`努力值（0–${d.maxEV}）`, `EVs (0–${d.maxEV})`)}</span>
        <span className="text-right text-[11px] text-muted-foreground">{t("实际能力", "Total")}</span>
        {statNames().map((name, i) => (
          <StatRow key={name} d={d} i={i} name={name} up={up === i} down={down === i} />
        ))}
      </div>
      <div className="flex items-center gap-4 rounded-xl border bg-black/10 px-4 py-3">
        <div className="flex min-w-0 flex-1 flex-col gap-1.5">
          <div className="flex justify-between text-xs">
            <span className="text-muted-foreground">{t("努力值合计", "EV total")}</span>
            <span className={cn("tabular font-mono", d.evMax > 0 && d.evTotal > d.evMax && "text-destructive")}>
              {d.evTotal}
              {d.evMax > 0 && ` / ${d.evMax}`}
            </span>
          </div>
          <Progress value={evPct} className="h-1.5" />
        </div>
        <div className="flex gap-2">
          <Button variant="secondary" size="sm" onClick={() => void edit("maxIVs")}>
            {t("个体值全满", "Max IVs")}
          </Button>
          <Button variant="secondary" size="sm" onClick={() => void edit("randomIVs")}>
            {t("随机个体值", "Random IVs")}
          </Button>
          <Button variant="secondary" size="sm" onClick={() => void edit("clearEVs")}>
            {t("清空努力值", "Clear EVs")}
          </Button>
        </div>
      </div>
    </div>
  );
}

function StatRow({ d, i, name, up, down }: { d: Detail; i: number; name: string; up: boolean; down: boolean }) {
  const stat = d.stats[i];
  const pct = Math.min(100, (stat / (i === 0 ? 650 : 450)) * 100);
  return (
    <>
      <span className={cn("flex items-center gap-1 text-sm font-medium", up && "text-rose-300", down && "text-sky-300")}>
        {name}
        {up && <ArrowUpIcon className="size-3.5" />}
        {down && <ArrowDownIcon className="size-3.5" />}
      </span>
      <span className="tabular text-right font-mono text-sm text-muted-foreground">{d.bases[i]}</span>
      <div className="flex items-center gap-2.5">
        <CommitSlider value={d.ivs[i]} max={d.maxIV} onCommit={(v) => void edit("iv", v, i)} />
        <NumberInput className="h-7 w-12 px-1.5 text-center" min={0} max={d.maxIV} value={d.ivs[i]} onCommit={(v) => void edit("iv", v, i)} />
      </div>
      <div className="flex items-center gap-2.5">
        <CommitSlider value={d.evs[i]} max={d.maxEV} onCommit={(v) => void edit("ev", v, i)} />
        <NumberInput className="h-7 w-14 px-1.5 text-center" min={0} max={d.maxEV} value={d.evs[i]} onCommit={(v) => void edit("ev", v, i)} />
      </div>
      <div className="flex items-center gap-2.5">
        <div className="h-1.5 flex-1 overflow-hidden rounded-full bg-white/6">
          <div
            className="h-full rounded-full"
            style={{
              width: `${pct}%`,
              background: up
                ? "linear-gradient(90deg, #fb7185aa, #fda4af)"
                : down
                  ? "linear-gradient(90deg, #38bdf8aa, #7dd3fc)"
                  : "linear-gradient(90deg, color-mix(in oklch, var(--primary) 60%, transparent), var(--primary))",
            }}
          />
        </div>
        <span className="tabular w-9 text-right font-mono text-sm font-semibold">{stat}</span>
      </div>
    </>
  );
}

// ───────── Moves ─────────

function MovesTab({ d }: { d: Detail }) {
  const lists = useApp((s) => s.lists)!;
  const t = useT();
  return (
    <div className="flex flex-col gap-3">
      {d.moves.map((m, i) => {
        const c = typeColor(m.type);
        return (
          <div
            key={i}
            className="flex flex-col gap-2.5 rounded-xl border py-3 pr-3 pl-4"
            style={{
              background: m.id
                ? `linear-gradient(90deg, color-mix(in oklch, ${c} 14%, transparent), transparent 60%)`
                : undefined,
              boxShadow: m.id ? `inset 3px 0 0 0 ${c}` : undefined,
            }}
          >
            <div className="flex items-center gap-3">
              <span className="tabular w-3 font-mono text-xs text-muted-foreground">{i + 1}</span>
              <SearchSelect
                className="min-w-0 flex-1"
                width={320}
                options={lists.moves}
                value={m.id}
                onChange={(v) => void edit("move", v, i)}
                searchPlaceholder={t("搜索招式…", "Search moves…")}
                renderOption={(o) => (
                  <span className="flex w-full items-center justify-between gap-2">
                    {o.v === 0 ? <span className="text-muted-foreground">{t("（不会招式）", "(no move)")}</span> : o.t}
                    {o.type >= 0 && <TypeChip type={o.type} size="sm" />}
                  </span>
                )}
                renderValue={(o) => (o && o.v !== 0 ? o.t : <span className="text-muted-foreground">{t("（空）", "(empty)")}</span>)}
              />
              {m.id > 0 && <TypeChip type={m.type} />}
            </div>
            {m.id > 0 && (
              <div className="flex items-center gap-3 pl-6">
                <span className="tabular font-mono text-xs whitespace-nowrap text-muted-foreground">
                  PP {m.pp}/{m.ppMax}
                </span>
                <div className="flex-1" />
                <span className="text-xs whitespace-nowrap text-muted-foreground">{t("PP 提升", "PP Ups")}</span>
                <ToggleGroup
                  type="single"
                  variant="outline"
                  size="sm"
                  spacing={0}
                  value={String(m.ppUps)}
                  onValueChange={(v) => v && void edit("ppUps", Number(v), i)}
                >
                  {[0, 1, 2, 3].map((n) => (
                    <ToggleGroupItem key={n} value={String(n)} className="tabular w-8 font-mono">
                      {n}
                    </ToggleGroupItem>
                  ))}
                </ToggleGroup>
              </div>
            )}
          </div>
        );
      })}
      <div className="flex gap-2 pt-1">
        <Button variant="secondary" size="sm" onClick={() => void edit("suggestMoves")}>
          <WandSparklesIcon data-icon="inline-start" />
          {t("换成这个等级该会的招式", "Use Level-Up Moves for This Level")}
        </Button>
        <Button variant="secondary" size="sm" onClick={() => void edit("maxPPUps")}>
          {t("PP 提升全满", "Max PP Ups")}
        </Button>
        <Button variant="secondary" size="sm" onClick={() => void edit("healPP")}>
          {t("回满 PP", "Restore PP")}
        </Button>
      </div>
    </div>
  );
}

// ───────── Origin ─────────

function OriginTab({ d }: { d: Detail }) {
  const t = useT();
  return (
    <div className="flex flex-col gap-5">
      <div
        className={cn(
          "flex items-center gap-3 rounded-xl border px-4 py-3",
          d.mine ? "border-success/25 bg-success/6" : "border-warning/25 bg-warning/6",
        )}
      >
        <UserCheckIcon className={d.mine ? "text-success" : "text-warning"} />
        <div className="flex flex-1 flex-col">
          <span className="text-sm font-medium">{d.mine ? t("这是你自己的宝可梦", "This Pokémon is yours") : t("这是别人的宝可梦", "This Pokémon belongs to someone else")}</span>
          <span className="text-xs text-muted-foreground">
            {d.mine
              ? t("初训家和 ID 跟当前存档一致。", "Its original trainer and ID match this save.")
              : t(
                  "交换来的宝可梦等级高了可能不听话。改成你的就没这个问题。",
                  "Traded Pokémon at high levels may disobey. Making it yours avoids that.",
                )}
          </span>
        </div>
        {!d.mine && (
          <Button size="sm" variant="secondary" onClick={() => void edit("makeMine")}>
            {t("改成我的", "Make It Mine")}
          </Button>
        )}
      </div>
      <FieldGroup className="grid grid-cols-2 gap-x-6 gap-y-5">
        <Field>
          <FieldLabel htmlFor="ot">{t("初训家", "Original Trainer")}</FieldLabel>
          <TextCommitInput id="ot" value={d.ot} onCommit={(v) => void edit("ot", v)} />
        </Field>
        <Field>
          <FieldLabel>{t("初训家性别", "OT Gender")}</FieldLabel>
          <ToggleGroup
            type="single"
            variant="outline"
            spacing={0}
            value={String(d.otGender)}
            onValueChange={(v) => v && void edit("otGender", Number(v))}
            className="w-full"
          >
            <ToggleGroupItem value="0" className="flex-1">
              {t("男", "Male")}
            </ToggleGroupItem>
            <ToggleGroupItem value="1" className="flex-1">
              {t("女", "Female")}
            </ToggleGroupItem>
          </ToggleGroup>
        </Field>
        <Field>
          <FieldLabel htmlFor="tid">{t("表 ID", "Trainer ID")}</FieldLabel>
          <NumberInput id="tid" min={0} max={65535} value={d.tid} onCommit={(v) => void edit("tid", v)} />
        </Field>
        <Field>
          <FieldLabel htmlFor="sid">{t("里 ID", "Secret ID")}</FieldLabel>
          <NumberInput id="sid" min={0} max={65535} value={d.sid} onCommit={(v) => void edit("sid", v)} />
          <FieldDescription>{t("里 ID 会影响闪光判定。改了 ID 之后闪光可能会变。", "The Secret ID affects shininess. Changing the IDs may change whether it is shiny.")}</FieldDescription>
        </Field>
      </FieldGroup>
      <dl className="grid grid-cols-[auto_1fr] gap-x-6 gap-y-2.5 rounded-xl border bg-black/10 px-4 py-3 text-sm">
        <dt className="text-muted-foreground">{t("相遇", "Met")}</dt>
        <dd>
          {d.met}
          {d.metLevel > 0 && <span className="text-muted-foreground">{t(` · 当时 Lv. ${d.metLevel}`, ` · at Lv. ${d.metLevel}`)}</span>}
        </dd>
        <dt className="text-muted-foreground">PID</dt>
        <dd className="tabular font-mono select-text">{d.pid}</dd>
      </dl>
      {d.notes.length > 0 && (
        <Alert>
          <InfoIcon />
          <AlertTitle>{t("说明", "Notes")}</AlertTitle>
          <AlertDescription>
            <ul className="flex list-disc flex-col gap-1 pl-4">
              {d.notes.map((n) => (
                <li key={n}>{n}</li>
              ))}
            </ul>
          </AlertDescription>
        </Alert>
      )}
    </div>
  );
}

// ───────── Legality ─────────

function LegalityTab({ d }: { d: Detail }) {
  const [verbose, setVerbose] = useState(false);
  const [report, setReport] = useState<string | null>(null);
  const t = useT();
  const key = JSON.stringify(d); // Recheck whenever the Pokémon changes

  useEffect(() => {
    let alive = true;
    setReport(null);
    rpc<{ legal: boolean; report: string }>("legality", { slot: d.slot, verbose })
      .then((r) => alive && setReport(r.report))
      .catch((e) => {
        if (alive) fail(e);
      });
    return () => {
      alive = false;
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [key, verbose]);

  return (
    <div className="flex flex-col gap-4">
      <Alert className={d.legal ? "border-success/25" : "border-warning/25"}>
        {d.legal ? <BadgeCheckIcon className="text-success" /> : <ShieldAlertIcon className="text-warning" />}
        <AlertTitle>{d.legal ? t("检查通过", "Passed") : t("有不合法的地方", "Some things are not legal")}</AlertTitle>
        <AlertDescription>
          {t(
            "这只影响联机交换和对战时的检查。单机玩改了不合法的数值，游戏里一般照样能用。",
            "This only matters for checks in online trades and battles. In single-player, illegal values usually still work in the game.",
          )}
        </AlertDescription>
      </Alert>
      <Field orientation="horizontal" className="w-fit">
        <Switch id="verbose" checked={verbose} onCheckedChange={setVerbose} />
        <FieldLabel htmlFor="verbose">{t("显示详细检查过程", "Show detailed checks")}</FieldLabel>
      </Field>
      <div className="min-h-32 rounded-xl border bg-black/20 p-4">
        {report === null ? (
          <Spinner />
        ) : (
          <pre className="font-mono text-xs leading-relaxed whitespace-pre-wrap text-foreground/85 select-text">{report}</pre>
        )}
      </div>
    </div>
  );
}

// ───────── Empty slot ─────────

function EmptySlot({ d }: { d: EmptyDetail }) {
  const lists = useApp((s) => s.lists)!;
  const [species, setSpecies] = useState(0);
  const [level, setLevel] = useState(5);
  const t = useT();
  const where = d.slot.party
    ? t(`队伍第 ${d.slot.index + 1} 位`, `Party slot ${d.slot.index + 1}`)
    : t(`${d.boxName ?? "盒子"} · 第 ${d.slot.index + 1} 格`, `${d.boxName ?? "Box"} · Slot ${d.slot.index + 1}`);

  if (d.needsRom)
    return (
      <Empty className="surface flex-none rounded-3xl py-14">
        <EmptyHeader>
          <EmptyMedia variant="icon">
            <ShieldAlertIcon />
          </EmptyMedia>
          <EmptyTitle>{t("认不出这只宝可梦", "Unrecognized Pokémon")}</EmptyTitle>
          <EmptyDescription>
            {t(
              "这个存档是改版游戏，它加了原版没有的种类。选一下对应的 ROM（.gba），就能按 ROM 里的数据显示和修改。",
              "This save is from a ROM hack that adds species the original game doesn't have. Choose its ROM (.gba) to show and edit it with the ROM's data.",
            )}
          </EmptyDescription>
        </EmptyHeader>
        <EmptyContent>
          <Button onClick={() => void setRom()}>{t("选择 ROM 文件…", "Choose ROM File…")}</Button>
        </EmptyContent>
      </Empty>
    );

  return (
    <Empty className="surface flex-none rounded-3xl py-14">
      <EmptyHeader>
        <EmptyMedia variant="icon">
          <SparklesIcon />
        </EmptyMedia>
        <EmptyTitle>{t(`${where}是空的`, `${where} is empty`)}</EmptyTitle>
        <EmptyDescription>{t("放一只新的宝可梦进来，或者粘贴、导入一只。", "Add a new Pokémon here, or paste or import one.")}</EmptyDescription>
      </EmptyHeader>
      <EmptyContent className="max-w-md">
        <div className="flex w-full gap-2">
          <SearchSelect
            className="flex-1"
            options={lists.species}
            value={species}
            onChange={setSpecies}
            placeholder={t("选种类…", "Choose species…")}
            searchPlaceholder={t("搜索种类或编号…", "Search species or number…")}
          />
          <NumberInput className="w-20" min={1} max={100} value={level} onCommit={setLevel} aria-label={t("等级", "Level")} />
          <Button disabled={!species} onClick={() => void createPokemon(species, level)}>
            {t("放进来", "Add")}
          </Button>
        </div>
        <div className="flex gap-2">
          <Button variant="ghost" size="sm" onClick={() => void pastePokemon(d.slot)}>
            <ClipboardPasteIcon data-icon="inline-start" />
            {t("粘贴", "Paste")}
          </Button>
          <Button variant="ghost" size="sm" onClick={() => void importHere()}>
            <DownloadIcon data-icon="inline-start" />
            {t("从文件导入", "Import from File")}
          </Button>
        </div>
      </EmptyContent>
    </Empty>
  );
}

// ───────── Main body ─────────

export function PokemonEditor() {
  const detail = useApp((s) => s.detail);
  const legality = useApp((s) => s.info?.legality ?? true);
  const [tabState, setTab] = useState("summary");
  const tab = !legality && tabState === "legality" ? "summary" : tabState;
  const t = useT();

  if (!detail)
    return (
      <div className="flex flex-1 flex-col gap-4 pr-6">
        <Skeleton className="h-40 rounded-3xl" />
        <Skeleton className="h-96 rounded-3xl" />
      </div>
    );

  return (
    <div className="flex min-w-0 flex-1 flex-col gap-4 overflow-y-auto pt-1 pr-6 pb-6 *:shrink-0">
      {detail.empty ? (
        <EmptySlot d={detail} />
      ) : (
        <>
          <Hero d={detail} />
          <Tabs value={tab} onValueChange={setTab} className="gap-4">
            <TabsList>
              <TabsTrigger value="summary">{t("概要", "Summary")}</TabsTrigger>
              <TabsTrigger value="stats">{t("能力值", "Stats")}</TabsTrigger>
              <TabsTrigger value="moves">{t("招式", "Moves")}</TabsTrigger>
              <TabsTrigger value="origin">{t("来历", "Origin")}</TabsTrigger>
              {legality && <TabsTrigger value="legality">{t("合法性", "Legality")}</TabsTrigger>}
            </TabsList>
            <div className="surface rounded-3xl p-6">
              <TabsContent value="summary">
                <SummaryTab d={detail} />
              </TabsContent>
              <TabsContent value="stats">
                <StatsTab d={detail} />
              </TabsContent>
              <TabsContent value="moves">
                <MovesTab d={detail} />
              </TabsContent>
              <TabsContent value="origin">
                <OriginTab d={detail} />
              </TabsContent>
              {legality && (
                <TabsContent value="legality">
                  <LegalityTab d={detail} />
                </TabsContent>
              )}
            </div>
          </Tabs>
        </>
      )}
    </div>
  );
}
