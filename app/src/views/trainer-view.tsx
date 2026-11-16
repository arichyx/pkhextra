import { useEffect, useState } from "react";
import { ClockIcon, CoinsIcon, IdCardIcon, TrophyIcon, WalletIcon } from "lucide-react";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Field, FieldDescription, FieldGroup, FieldLabel } from "@/components/ui/field";
import { Skeleton } from "@/components/ui/skeleton";
import { NumberInput, TextCommitInput } from "@/components/number-input";
import { type SaveInfo, type Trainer, rpc } from "@/lib/api";
import { fmt } from "@/lib/pokemon";
import { fail, useApp } from "@/lib/store";

export function TrainerView() {
  const epoch = useApp((s) => s.epoch);
  const [t, setT] = useState<Trainer | null>(null);

  useEffect(() => {
    rpc<Trainer>("trainer").then(setT).catch(fail);
  }, [epoch]);

  if (!t) return <Skeleton className="m-6 h-96 rounded-3xl" />;

  const change = async (field: string, value: unknown) => {
    try {
      setT(await rpc<Trainer>("setTrainer", { field, value }));
      if (field === "name") {
        const info = await rpc<SaveInfo>("info");
        useApp.setState({ info });
      }
    } catch (e) {
      fail(e);
      setT({ ...t }); // 让输入框恢复原值
    }
  };

  return (
    <div className="grid min-h-0 flex-1 auto-rows-min grid-cols-2 gap-5 overflow-y-auto px-6 pb-6">
      <Card className="col-span-2 overflow-visible">
        <CardHeader>
          <CardTitle className="flex items-center gap-2 text-lg">
            <IdCardIcon className="size-5 text-primary" />
            训练家卡片
          </CardTitle>
          <CardDescription>{t.game}</CardDescription>
        </CardHeader>
        <CardContent>
          <FieldGroup className="grid grid-cols-3 gap-6">
            <Field data-disabled={!t.canRename || undefined}>
              <FieldLabel htmlFor="tname">名字</FieldLabel>
              <TextCommitInput
                id="tname"
                value={t.name}
                disabled={!t.canRename}
                maxLength={t.maxNameLength}
                onCommit={(v) => void change("name", v)}
              />
              <FieldDescription>
                {t.canRename ? `最多 ${t.maxNameLength} 个字` : "这个汉化版的中文编码不认识，名字不能改"}
              </FieldDescription>
            </Field>
            <Field>
              <FieldLabel>表 ID / 里 ID</FieldLabel>
              <div className="flex h-9 items-center gap-2 font-mono text-sm">
                <span className="tabular">{String(t.tid).padStart(5, "0")}</span>
                <span className="text-muted-foreground">/</span>
                <span className="tabular text-muted-foreground">{String(t.sid).padStart(5, "0")}</span>
              </div>
              <FieldDescription>ID 决定哪些宝可梦算“你的”，这里不让改。</FieldDescription>
            </Field>
            <Field>
              <FieldLabel>性别</FieldLabel>
              <div className="flex h-9 items-center text-sm">{t.gender === 1 ? "女孩" : "男孩"}</div>
            </Field>
          </FieldGroup>
        </CardContent>
      </Card>

      <Card>
        <CardHeader>
          <CardTitle className="flex items-center gap-2">
            <WalletIcon className="size-4 text-primary" />
            金钱
          </CardTitle>
          <CardDescription>最多 {fmt(t.maxMoney)}</CardDescription>
        </CardHeader>
        <CardContent>
          <NumberInput
            className="h-12 text-2xl font-semibold"
            min={0}
            max={t.maxMoney}
            value={t.money}
            onCommit={(v) => void change("money", v)}
          />
        </CardContent>
      </Card>

      <Card>
        <CardHeader>
          <CardTitle className="flex items-center gap-2">
            <ClockIcon className="size-4 text-primary" />
            游戏时间
          </CardTitle>
          <CardDescription>时 : 分 : 秒</CardDescription>
        </CardHeader>
        <CardContent className="flex items-center gap-2">
          <NumberInput className="h-12 text-center text-2xl font-semibold" min={0} max={999} value={t.hours} onCommit={(v) => void change("hours", v)} />
          <span className="text-xl text-muted-foreground">:</span>
          <NumberInput className="h-12 text-center text-2xl font-semibold" min={0} max={59} value={t.minutes} onCommit={(v) => void change("minutes", v)} />
          <span className="text-xl text-muted-foreground">:</span>
          <NumberInput className="h-12 text-center text-2xl font-semibold" min={0} max={59} value={t.seconds} onCommit={(v) => void change("seconds", v)} />
        </CardContent>
      </Card>

      {t.coins !== undefined && (
        <Card>
          <CardHeader>
            <CardTitle className="flex items-center gap-2">
              <CoinsIcon className="size-4 text-primary" />
              代币
            </CardTitle>
            <CardDescription>游戏城用，最多 {fmt(t.maxCoins)}</CardDescription>
          </CardHeader>
          <CardContent>
            <NumberInput className="h-12 text-2xl font-semibold" min={0} max={t.maxCoins} value={t.coins} onCommit={(v) => void change("coins", v)} />
          </CardContent>
        </Card>
      )}

      {t.bp !== undefined && (
        <Card>
          <CardHeader>
            <CardTitle className="flex items-center gap-2">
              <TrophyIcon className="size-4 text-primary" />
              对战点数 BP
            </CardTitle>
            <CardDescription>对战设施里换道具用，最多 {fmt(t.maxBp)}</CardDescription>
          </CardHeader>
          <CardContent>
            <NumberInput className="h-12 text-2xl font-semibold" min={0} max={t.maxBp} value={t.bp} onCommit={(v) => void change("bp", v)} />
          </CardContent>
        </Card>
      )}
    </div>
  );
}
