import { useEffect, useState } from "react";
import { ClockIcon, CoinsIcon, IdCardIcon, TrophyIcon, WalletIcon } from "lucide-react";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Field, FieldDescription, FieldGroup, FieldLabel } from "@/components/ui/field";
import { Skeleton } from "@/components/ui/skeleton";
import { NumberInput, TextCommitInput } from "@/components/number-input";
import { type SaveInfo, type Trainer, rpc } from "@/lib/api";
import { fmt, useT } from "@/lib/i18n";
import { fail, useApp } from "@/lib/store";

export function TrainerView() {
  const epoch = useApp((s) => s.epoch);
  const t = useT();
  const [tr, setTr] = useState<Trainer | null>(null);

  useEffect(() => {
    rpc<Trainer>("trainer").then(setTr).catch(fail);
  }, [epoch]);

  if (!tr) return <Skeleton className="m-6 h-96 rounded-3xl" />;

  const change = async (field: string, value: unknown) => {
    try {
      setTr(await rpc<Trainer>("setTrainer", { field, value }));
      if (field === "name") {
        const info = await rpc<SaveInfo>("info");
        useApp.setState({ info });
      }
    } catch (e) {
      fail(e);
      setTr({ ...tr }); // Restore the input to its original value
    }
  };

  return (
    <div className="grid min-h-0 flex-1 auto-rows-min grid-cols-2 gap-5 overflow-y-auto px-6 pb-6">
      <Card className="col-span-2 overflow-visible">
        <CardHeader>
          <CardTitle className="flex items-center gap-2 text-lg">
            <IdCardIcon className="size-5 text-primary" />
            {t("训练家卡片", "Trainer Card")}
          </CardTitle>
          <CardDescription>{tr.game}</CardDescription>
        </CardHeader>
        <CardContent>
          <FieldGroup className="grid grid-cols-3 gap-6">
            <Field data-disabled={!tr.canRename || undefined}>
              <FieldLabel htmlFor="tname">{t("名字", "Name")}</FieldLabel>
              <TextCommitInput
                id="tname"
                value={tr.name}
                disabled={!tr.canRename}
                maxLength={tr.maxNameLength}
                onCommit={(v) => void change("name", v)}
              />
              <FieldDescription>
                {tr.canRename
                  ? t(`最多 ${tr.maxNameLength} 个字`, `Up to ${tr.maxNameLength} characters`)
                  : t("这个汉化版的中文编码不认识，名字不能改", "This fan translation uses an unknown Chinese encoding, so the name cannot be changed")}
              </FieldDescription>
            </Field>
            <Field>
              <FieldLabel>{t("表 ID / 里 ID", "Trainer ID / Secret ID")}</FieldLabel>
              <div className="flex h-9 items-center gap-2 font-mono text-sm">
                <span className="tabular">{String(tr.tid).padStart(5, "0")}</span>
                <span className="text-muted-foreground">/</span>
                <span className="tabular text-muted-foreground">{String(tr.sid).padStart(5, "0")}</span>
              </div>
              <FieldDescription>{t("ID 决定哪些宝可梦算“你的”，这里不让改。", "The IDs decide which Pokémon count as yours, so they can't be changed here.")}</FieldDescription>
            </Field>
            <Field>
              <FieldLabel>{t("性别", "Gender")}</FieldLabel>
              <div className="flex h-9 items-center text-sm">{tr.gender === 1 ? t("女孩", "Girl") : t("男孩", "Boy")}</div>
            </Field>
          </FieldGroup>
        </CardContent>
      </Card>

      <Card>
        <CardHeader>
          <CardTitle className="flex items-center gap-2">
            <WalletIcon className="size-4 text-primary" />
            {t("金钱", "Money")}
          </CardTitle>
          <CardDescription>{t(`最多 ${fmt(tr.maxMoney)}`, `Up to ${fmt(tr.maxMoney)}`)}</CardDescription>
        </CardHeader>
        <CardContent>
          <NumberInput
            className="h-12 text-2xl font-semibold"
            min={0}
            max={tr.maxMoney}
            value={tr.money}
            onCommit={(v) => void change("money", v)}
          />
        </CardContent>
      </Card>

      <Card>
        <CardHeader>
          <CardTitle className="flex items-center gap-2">
            <ClockIcon className="size-4 text-primary" />
            {t("游戏时间", "Play Time")}
          </CardTitle>
          <CardDescription>{t("时 : 分 : 秒", "Hours : minutes : seconds")}</CardDescription>
        </CardHeader>
        <CardContent className="flex items-center gap-2">
          <NumberInput className="h-12 text-center text-2xl font-semibold" min={0} max={999} value={tr.hours} onCommit={(v) => void change("hours", v)} />
          <span className="text-xl text-muted-foreground">:</span>
          <NumberInput className="h-12 text-center text-2xl font-semibold" min={0} max={59} value={tr.minutes} onCommit={(v) => void change("minutes", v)} />
          <span className="text-xl text-muted-foreground">:</span>
          <NumberInput className="h-12 text-center text-2xl font-semibold" min={0} max={59} value={tr.seconds} onCommit={(v) => void change("seconds", v)} />
        </CardContent>
      </Card>

      {tr.coins !== undefined && (
        <Card>
          <CardHeader>
            <CardTitle className="flex items-center gap-2">
              <CoinsIcon className="size-4 text-primary" />
              {t("代币", "Coins")}
            </CardTitle>
            <CardDescription>{t(`游戏城用，最多 ${fmt(tr.maxCoins)}`, `For the Game Corner, up to ${fmt(tr.maxCoins)}`)}</CardDescription>
          </CardHeader>
          <CardContent>
            <NumberInput className="h-12 text-2xl font-semibold" min={0} max={tr.maxCoins} value={tr.coins} onCommit={(v) => void change("coins", v)} />
          </CardContent>
        </Card>
      )}

      {tr.bp !== undefined && (
        <Card>
          <CardHeader>
            <CardTitle className="flex items-center gap-2">
              <TrophyIcon className="size-4 text-primary" />
              {t("对战点数 BP", "Battle Points (BP)")}
            </CardTitle>
            <CardDescription>{t(`对战设施里换道具用，最多 ${fmt(tr.maxBp)}`, `Traded for items at battle facilities, up to ${fmt(tr.maxBp)}`)}</CardDescription>
          </CardHeader>
          <CardContent>
            <NumberInput className="h-12 text-2xl font-semibold" min={0} max={tr.maxBp} value={tr.bp} onCommit={(v) => void change("bp", v)} />
          </CardContent>
        </Card>
      )}
    </div>
  );
}
