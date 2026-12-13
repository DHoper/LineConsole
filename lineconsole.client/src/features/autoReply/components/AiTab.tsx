import { AlertTriangle, Loader2, Send, Sparkles, UserRound } from 'lucide-react';
import { useState } from 'react';
import { Link } from 'react-router-dom';
import { toast } from 'sonner';

import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/components/ui/select';
import { Switch } from '@/components/ui/switch';
import { Textarea } from '@/components/ui/textarea';
import { formatNumber } from '@/features/friends/utils/format';
import { useTags } from '@/features/tags/api/tagsAPI';
import { TagChip } from '@/features/tags/components/TagChip';

import { type AiTestResult, AUTO_REPLY_LIMITS, type AutoReplySettings, useAutoReplyActions } from '../api/autoReplyAPI';

const NO_TAG = 'none';

const EXAMPLE = `店名：
地址：（怎麼走、附近的捷運站或停車場）
營業時間以「營業時間外」分頁的設定為準
菜單和價格：
付款方式：
可不可以帶寵物、有沒有插座、Wi-Fi：
外帶、外送：
常見問題：`;

/**
 * AI 客服：關鍵字對不到時，讓 AI 照店家資料回答。
 * 只照這裡寫的資料回答，不知道的就請店員處理（貼標籤，店員到好友管理篩選）。
 */
export default function AiTab({ accountId, settings }: { accountId: string; settings: AutoReplySettings }) {
    const [enabled, setEnabled] = useState(settings.aiEnabled);
    const [knowledge, setKnowledge] = useState(settings.aiKnowledge);
    const [handoffTagId, setHandoffTagId] = useState<string | null>(settings.aiHandoffTagId);
    const [outsideHoursOnly, setOutsideHoursOnly] = useState(settings.aiOutsideHoursOnly);
    const { data: tags = [] } = useTags(accountId);
    const { saveAi } = useAutoReplyActions(accountId);
    const usage = settings.ai;
    const handoffTag = tags.find((t) => t.id === handoffTagId);

    const save = () => {
        if (enabled && !knowledge.trim()) {
            toast.warning('開啟 AI 客服前，請先填店家資料');
            return;
        }
        saveAi.mutate(
            { enabled, knowledge, handoffTagId, outsideHoursOnly },
            { onSuccess: () => toast.success(enabled ? '已儲存，AI 客服開始幫你回覆' : '已儲存（AI 客服目前關閉）') },
        );
    };

    return (
        <div className="grid gap-6 lg:grid-cols-[1fr_360px]">
            <div className="space-y-4">
                {!usage.available && (
                    <div role="alert" className="flex gap-2 rounded-md border border-amber-300 bg-amber-50 p-3 text-sm text-amber-900 dark:bg-amber-950 dark:text-amber-100">
                        <AlertTriangle className="h-4 w-4 mt-0.5 shrink-0" />
                        <p>{usage.unavailableReason ?? 'AI 客服暫時不能用'}。店家資料可以先填好存起來。</p>
                    </div>
                )}

                <Card>
                    <CardHeader className="flex flex-row items-start justify-between gap-4">
                        <div className="space-y-1.5">
                            <CardTitle className="text-base flex items-center gap-2">
                                <Sparkles className="h-4 w-4 text-primary" />
                                <Label htmlFor="ai-enabled">AI 客服</Label>
                            </CardTitle>
                            <CardDescription>
                                客人傳的話對不到關鍵字時，由 AI 照你寫的店家資料回答。資料裡沒寫的、要訂位或客訴的，AI 會請客人稍等，交給店員處理。
                            </CardDescription>
                        </div>
                        <Switch id="ai-enabled" checked={enabled} onCheckedChange={setEnabled} disabled={!usage.available && !enabled} />
                    </CardHeader>
                    <CardContent className="space-y-5">
                        <div className="space-y-1.5">
                            <div className="flex items-baseline justify-between gap-2">
                                <Label htmlFor="ai-knowledge">店家資料</Label>
                                <span className="text-xs text-muted-foreground tabular-nums">
                                    {knowledge.length} / {AUTO_REPLY_LIMITS.knowledge}
                                </span>
                            </div>
                            <Textarea
                                id="ai-knowledge"
                                rows={14}
                                maxLength={AUTO_REPLY_LIMITS.knowledge}
                                placeholder={EXAMPLE}
                                value={knowledge}
                                onChange={(e) => setKnowledge(e.target.value)}
                            />
                            <p className="text-xs text-muted-foreground">
                                一行寫一件事最清楚。營業時間不用寫，AI 會看「營業時間外」分頁的設定。價格、活動有變記得回來改。
                            </p>
                        </div>

                        <div className="space-y-1.5">
                            <Label htmlFor="ai-handoff">要找真人時，幫客人貼這個標籤</Label>
                            <Select value={handoffTagId ?? NO_TAG} onValueChange={(v) => setHandoffTagId(v === NO_TAG ? null : v)}>
                                <SelectTrigger id="ai-handoff" className="w-full sm:w-72">
                                    <SelectValue />
                                </SelectTrigger>
                                <SelectContent>
                                    <SelectItem value={NO_TAG}>不貼標籤</SelectItem>
                                    {tags.map((t) => (
                                        <SelectItem key={t.id} value={t.id}>
                                            {t.name}
                                        </SelectItem>
                                    ))}
                                </SelectContent>
                            </Select>
                            <p className="text-xs text-muted-foreground">
                                {handoffTag ? (
                                    <>
                                        到
                                        <Link to={`/friends?tag=${handoffTag.id}`} className="underline underline-offset-2 mx-0.5">
                                            好友管理
                                        </Link>
                                        篩選 <TagChip tag={handoffTag} className="align-middle" /> 就知道誰在等你回覆。
                                    </>
                                ) : (
                                    '建議先到「標籤」頁新增一個「需要真人回覆」，店員每天看一下就不會漏掉客人。'
                                )}
                            </p>
                        </div>

                        <div className="flex items-start justify-between gap-4 rounded-md border p-3">
                            <div>
                                <Label htmlFor="ai-outside">只在休息時間用 AI</Label>
                                <p className="text-xs text-muted-foreground mt-0.5">營業時間由店員自己回，休息時間才讓 AI 先回答（營業時間在「營業時間外」分頁設定）。</p>
                            </div>
                            <Switch id="ai-outside" checked={outsideHoursOnly} onCheckedChange={setOutsideHoursOnly} />
                        </div>

                        <p className="text-xs text-muted-foreground">
                            開啟後，客人傳的訊息、最近幾句對話和你填的店家資料，會送到 AI 服務（{usage.provider}）產生回答。
                        </p>
                    </CardContent>
                </Card>

                <div className="flex justify-end">
                    <Button onClick={save} disabled={saveAi.isPending}>
                        {saveAi.isPending && <Loader2 className="h-4 w-4 animate-spin" />}
                        儲存
                    </Button>
                </div>
            </div>

            <div className="space-y-4 lg:sticky lg:top-6 self-start">
                <Card>
                    <CardHeader>
                        <CardTitle className="text-base">本月 AI 回覆次數</CardTitle>
                        <CardDescription>整個工作區一起算（含試問），每月 1 號重新計算。</CardDescription>
                    </CardHeader>
                    <CardContent className="space-y-2">
                        <p className="text-2xl font-bold tabular-nums">
                            {formatNumber(usage.usedThisMonth)}
                            <span className="text-base font-normal text-muted-foreground"> / {formatNumber(usage.monthlyLimit)}</span>
                        </p>
                        <div className="h-2 rounded-full bg-muted overflow-hidden" aria-hidden>
                            <div
                                className={`h-full ${usage.usedThisMonth >= usage.monthlyLimit ? 'bg-destructive' : 'bg-primary'}`}
                                style={{ width: `${Math.min(100, (usage.usedThisMonth / Math.max(1, usage.monthlyLimit)) * 100)}%` }}
                            />
                        </div>
                        <p className="text-xs text-muted-foreground">用完之後 AI 先不回答，改用休息時間的自動回覆（有開的話）。</p>
                    </CardContent>
                </Card>

                <TryAi accountId={accountId} disabled={!usage.available} />
            </div>
        </div>
    );
}

/** 試問 AI：用「已儲存」的店家資料回答，不會傳給客人 */
function TryAi({ accountId, disabled }: { accountId: string; disabled: boolean }) {
    const [question, setQuestion] = useState('');
    const [result, setResult] = useState<{ question: string; answer: AiTestResult } | null>(null);
    const { testAi } = useAutoReplyActions(accountId);

    const ask = (e: React.FormEvent) => {
        e.preventDefault();
        const q = question.trim();
        if (!q) return;
        testAi.mutate(q, {
            onSuccess: (r) => {
                if (r.data) setResult({ question: q, answer: r.data });
                setQuestion('');
            },
        });
    };

    return (
        <Card>
            <CardHeader>
                <CardTitle className="text-base">試問 AI</CardTitle>
                <CardDescription>扮演客人問一句，看 AI 會怎麼回。用的是已經儲存的店家資料，不會傳給任何客人。</CardDescription>
            </CardHeader>
            <CardContent className="space-y-3">
                {result && (
                    <div className="space-y-2 rounded-lg bg-[#8cabd9] dark:bg-[#3b4f6e] p-3 text-sm" aria-live="polite">
                        <div className="flex justify-end">
                            <p className="max-w-[85%] rounded-2xl rounded-tr-sm bg-[#06c755] px-3 py-2 text-white whitespace-pre-wrap break-words">{result.question}</p>
                        </div>
                        <div className="flex">
                            <p className="max-w-[85%] rounded-2xl rounded-tl-sm bg-white px-3 py-2 text-[#111] whitespace-pre-wrap break-words">{result.answer.reply}</p>
                        </div>
                        {result.answer.needsHuman && (
                            <Badge variant="secondary" className="gap-1">
                                <UserRound className="h-3 w-3" />
                                會轉給店員（貼標籤）
                            </Badge>
                        )}
                    </div>
                )}
                <form onSubmit={ask} className="flex gap-2">
                    <Input
                        aria-label="想問 AI 的問題"
                        maxLength={AUTO_REPLY_LIMITS.question}
                        placeholder="例如：可以帶狗狗嗎？"
                        value={question}
                        disabled={disabled}
                        onChange={(e) => setQuestion(e.target.value)}
                    />
                    <Button type="submit" size="icon" aria-label="問 AI" disabled={disabled || testAi.isPending || !question.trim()}>
                        {testAi.isPending ? <Loader2 className="h-4 w-4 animate-spin" /> : <Send className="h-4 w-4" />}
                    </Button>
                </form>
            </CardContent>
        </Card>
    );
}
