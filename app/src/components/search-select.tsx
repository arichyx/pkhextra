import { type ReactNode, useMemo, useState } from "react";
import { ChevronsUpDownIcon } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Command, CommandEmpty, CommandGroup, CommandInput, CommandItem, CommandList } from "@/components/ui/command";
import { Popover, PopoverContent, PopoverTrigger } from "@/components/ui/popover";
import { cn } from "@/lib/utils";

export interface SearchOption {
  v: number;
  t: string;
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
  /** 下拉宽度 */
  width?: number;
}

/** 可搜索的下拉框（种类、招式、道具这种几百项的列表）。按包含关系过滤，中文好用。 */
export function SearchSelect<T extends SearchOption>({
  options,
  value,
  onChange,
  placeholder = "选择…",
  searchPlaceholder = "搜索…",
  renderOption,
  renderValue,
  disabled,
  className,
  id,
  width = 300,
}: Props<T>) {
  const [open, setOpen] = useState(false);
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
          filter={(itemValue, search) => (itemValue.toLowerCase().includes(search.trim().toLowerCase()) ? 1 : 0)}
        >
          <CommandInput placeholder={searchPlaceholder} />
          <CommandList className="max-h-72">
            <CommandEmpty>没有找到</CommandEmpty>
            <CommandGroup>
              {open &&
                options.map((o) => (
                  <CommandItem
                    key={o.v}
                    value={`${o.t} #${o.v}`}
                    data-checked={o.v === value}
                    onSelect={() => {
                      onChange(o.v);
                      setOpen(false);
                    }}
                  >
                    {renderOption ? renderOption(o) : o.t}
                  </CommandItem>
                ))}
            </CommandGroup>
          </CommandList>
        </Command>
      </PopoverContent>
    </Popover>
  );
}
