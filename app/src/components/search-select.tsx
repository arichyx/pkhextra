import { type ReactNode, useMemo, useState } from "react";
import { ChevronsUpDownIcon } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Command, CommandEmpty, CommandGroup, CommandInput, CommandItem, CommandList } from "@/components/ui/command";
import { Popover, PopoverContent, PopoverTrigger } from "@/components/ui/popover";
import { useT } from "@/lib/i18n";
import { cn } from "@/lib/utils";

export interface SearchOption {
  v: number;
  t: string;
  /** Alias (e.g. the official translation); search finds it too */
  a?: string | null;
}

interface Props<T extends SearchOption> {
  options: T[];
  value: number;
  onChange: (value: number) => void;
  placeholder?: string;
  searchPlaceholder?: string;
  renderOption?: (o: T) => ReactNode;
  renderValue?: (o: T | undefined) => ReactNode;
  disabled?: boolean;
  className?: string;
  id?: string;
  /** Width of the dropdown */
  width?: number;
}

/** Search ignores case and full-/half-width ("糖果L" finds "糖果Ｌ"). */
const fold = (s: string) => s.normalize("NFKC").toLowerCase();

/** Searchable dropdown (lists with hundreds of entries: species, moves, items). Filters by containment, which works well for Chinese. */
export function SearchSelect<T extends SearchOption>({
  options,
  value,
  onChange,
  placeholder,
  searchPlaceholder,
  renderOption,
  renderValue,
  disabled,
  className,
  id,
  width = 300,
}: Props<T>) {
  const t = useT();
  placeholder ??= t("选择…", "Choose…");
  searchPlaceholder ??= t("搜索…", "Search…");
  const [open, setOpenState] = useState(false);
  const [query, setQuery] = useState("");
  const setOpen = (o: boolean) => {
    setOpenState(o);
    if (!o) setQuery("");
  };
  const q = fold(query.trim());
  /** Matched through the alias: show the alias, otherwise it's unclear why this entry matched */
  const byAlias = (o: T) => !!o.a && q !== "" && !fold(o.t).includes(q) && fold(o.a).includes(q);
  const current = useMemo(() => options.find((o) => o.v === value), [options, value]);

  return (
    <Popover open={open} onOpenChange={setOpen}>
      <PopoverTrigger asChild>
        <Button
          id={id}
          variant="outline"
          role="combobox"
          aria-expanded={open}
          disabled={disabled}
          className={cn("w-full justify-between font-normal", className)}
        >
          <span className={cn("flex min-w-0 items-center gap-2 truncate", !current && "text-muted-foreground")}>
            {renderValue ? renderValue(current) : (current?.t ?? placeholder)}
          </span>
          <ChevronsUpDownIcon data-icon="inline-end" className="opacity-50" />
        </Button>
      </PopoverTrigger>
      <PopoverContent className="p-0" style={{ width }} align="start">
        <Command
          filter={(itemValue, search) => (fold(itemValue).includes(fold(search.trim())) ? 1 : 0)}
        >
          <CommandInput placeholder={searchPlaceholder} value={query} onValueChange={setQuery} />
          <CommandList className="max-h-72">
            <CommandEmpty>{t("没有找到", "No results")}</CommandEmpty>
            <CommandGroup>
              {open &&
                options.map((o) => (
                  <CommandItem
                    key={o.v}
                    value={`${o.t} ${o.a ?? ""} #${o.v}`}
                    data-checked={o.v === value}
                    onSelect={() => {
                      onChange(o.v);
                      setOpen(false);
                    }}
                  >
                    {renderOption ? renderOption(o) : o.t}
                    {byAlias(o) && <span className="ml-auto shrink-0 text-xs text-muted-foreground">{t(`即“${o.a}”`, `aka “${o.a}”`)}</span>}
                  </CommandItem>
                ))}
            </CommandGroup>
          </CommandList>
        </Command>
      </PopoverContent>
    </Popover>
  );
}
