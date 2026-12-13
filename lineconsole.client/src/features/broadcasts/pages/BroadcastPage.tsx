import { AlertTriangle, ArrowLeft, Copy, FlaskConical, Image as ImageIcon, LayoutTemplate, Loader2, Save, Send, Trash2, Type, XCircle } from 'lucide-react';
import { type ReactNode, useEffect, useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router-dom';
import { toast } from 'sonner';

import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/components/ui/select';
import { Switch } from '@/components/ui/switch';
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table';
import { useCurrentAccount } from '@/features/accounts/stores/currentAccount';
import { formatDateTime, formatNumber } from '@/features/friends/utils/format';
import { useSegments, useTags } from '@/features/tags/api/tagsAPI';
import ConfirmDialog from '@/features/tags/components/ConfirmDialog';
import NoAccount from '@/features/tags/components/NoAccount';
import { TagChip } from '@/features/tags/components/TagChip';

import {
    type Broadcast,
    type BroadcastDetail,
    LIMITS,
    type MessageItem,
    type MessageKind,
    newMessage,
    type SaveBroadcastInput,
    useAudienceEstimate,
    useBroadcast,
    useBroadcastActions,
    useMessageQuota,
} from '../api/broadcastsAPI';
import BroadcastStatusBadge from '../components/BroadcastStatusBadge';
import { audienceText, clickRate } from '../components/broadcastText';
import LinePreview from '../components/LinePreview';
import MessageEditor from '../components/MessageEditor';
import SendDialog from '../components/SendDialog';
import TestSendDialog from '../components/TestSendDialog';

/** 一則推播：草稿就是編輯器；預約、發送中、已發送就是結果頁 */
export default function BroadcastPage() {
    const { id } = useParams();
    const account = useCurrentAccount();
    const accountId = account?.id ?? '';
    const { data, isLoading, isError } = useBroadcast(accountId, id);

    if (!account) return <NoAccount title="推播訊息" />;
    if (isLoading) return <p className="p-6 text-sm text-muted-foreground">載入中...</p>;
    if (isError || !data)
        return (
            <div className="p-6 max-w-5xl mx-auto space-y-4">
                <BackLink />
                <p className="text-muted-foreground">找不到這則推播，可能已經被刪除，或是屬於另一個官方帳號。</p>
            </div>
        );

    return data.broadcast.status === 'Draft' ? (
        <BroadcastEditor key={data.broadcast.id} accountId={accountId} accountName={account.channelName} broadcast={data.broadcast} />
    ) : (
        <BroadcastResult accountId={accountId} accountName={account.channelName} detail={data} />
    );
}

function BackLink() {
    return (
        <Link to="/broadcasts" className="inline-flex items-center gap-1 text-sm text-muted-foreground hover:text-foreground">
            <ArrowLeft className="h-4 w-4" />
            推播列表
        </Link>
    );
}

// ---------- 編輯器（草稿） ----------

const toInput = (b: Broadcast): SaveBroadcastInput => ({
    name: b.name,
    audience: b.audience,
    segmentId: b.segmentId,
    messages: b.messages,
    trackClicks: b.trackClicks,
    clickTagId: b.clickTag?.id ?? null,
});

const NO_TAG = 'none';

const ADD_BUTTONS: { type: MessageKind; label: string; icon: typeof Type }[] = [
    { type: 'text', label: '文字', icon: Type },
    { type: 'image', label: '圖片', icon: ImageIcon },
    { type: 'buttons', label: '按鈕卡片', icon: LayoutTemplate },
];

function BroadcastEditor({ accountId, accountName, broadcast }: { accountId: string; accountName: string; broadcast: Broadcast }) {
    const navigate = useNavigate();
    const [form, setForm] = useState<SaveBroadcastInput>(() => toInput(broadcast));
    const [saved, setSaved] = useState(() => JSON.stringify(toInput(broadcast)));
    const [dialog, setDialog] = useState<'send' | 'test' | 'delete' | null>(null);
    const { data: segments = [] } = useSegments(accountId);
    const { data: tags = [] } = useTags(accountId);
    const { data: estimate } = useAudienceEstimate(accountId, form.audience, form.segmentId);
    const { data: quota } = useMessageQuota(accountId);
    const actions = useBroadcastActions(accountId);
    const dirty = JSON.stringify(form) !== saved;

    // 有沒存的修改時，關分頁或重新整理先問一下
    useEffect(() => {
        if (!dirty) return;
        const warn = (e: BeforeUnloadEvent) => e.preventDefault();
        window.addEventListener('beforeunload', warn);
        return () => window.removeEventListener('beforeunload', warn);
    }, [dirty]);

    const set = (patch: Partial<SaveBroadcastInput>) => setForm((f) => ({ ...f, ...patch }));
    const setMessages = (fn: (list: MessageItem[]) => MessageItem[]) => setForm((f) => ({ ...f, messages: fn(f.messages) }));

    const save = async () => {
        const snapshot = JSON.stringify(form);
        await actions.save.mutateAsync({ id: broadcast.id, input: form });
        setSaved(snapshot);
    };

    const send = async (scheduledAt: string | null) => {
        try {
            if (dirty) await save();
            await actions.schedule.mutateAsync({ id: broadcast.id, scheduledAt });
            toast.success(scheduledAt ? `已預約在 ${formatDateTime(scheduledAt)} 發送` : '開始發送了，幾秒鐘後就會看到結果');
            setDialog(null);
        } catch {
            // 錯誤訊息已經跳出通知（例如訊息格式不對、預約時間已過）
        }
    };

    const audienceLabel = form.audience === 'All' ? '全部好友' : `分眾「${segments.find((s) => s.id === form.segmentId)?.name ?? '—'}」`;
    const canSend = form.messages.length > 0 && (form.audience === 'All' || !!form.segmentId);

    return (
        <div className="p-6 max-w-6xl mx-auto space-y-4">
            <BackLink />
            <div className="flex flex-wrap items-center justify-between gap-3">
                <div className="flex items-center gap-2">
                    <h1 className="text-2xl font-bold">編輯推播</h1>
                    <BroadcastStatusBadge broadcast={broadcast} />
                    {dirty && <span className="text-xs text-amber-600 dark:text-amber-400">有修改還沒儲存</span>}
                </div>
                <div className="flex flex-wrap gap-2">
                    <Button variant="ghost" size="sm" onClick={() => setDialog('delete')}>
                        <Trash2 className="h-4 w-4" />
                        刪除
                    </Button>
                    <Button
                        variant="outline"
                        size="sm"
                        disabled={actions.save.isPending || !dirty}
                        onClick={() => save().then(() => toast.success('已儲存草稿'), () => undefined)}
                    >
                        {actions.save.isPending ? <Loader2 className="h-4 w-4 animate-spin" /> : <Save className="h-4 w-4" />}
                        儲存草稿
                    </Button>
                    <Button variant="outline" size="sm" disabled={form.messages.length === 0} onClick={() => setDialog('test')}>
                        <FlaskConical className="h-4 w-4" />
                        測試發送
                    </Button>
                    <Button size="sm" disabled={!canSend} onClick={() => setDialog('send')}>
                        <Send className="h-4 w-4" />
                        發送…
                    </Button>
                </div>
            </div>

            <div className="grid gap-6 lg:grid-cols-[1fr_320px]">
                <div className="space-y-6 min-w-0">
                    <Card>
                        <CardContent className="pt-6 space-y-5">
                            <div className="space-y-1.5">
                                <Label htmlFor="broadcast-name">名稱（只有你和同事看得到）</Label>
                                <Input id="broadcast-name" maxLength={100} placeholder="例如：週末優惠" value={form.name} onChange={(e) => set({ name: e.target.value })} />
                            </div>

                            <div className="space-y-2">
                                <Label>發給誰</Label>
                                <div className="flex flex-wrap items-center gap-2">
                                    <div className="inline-flex rounded-md border p-0.5" role="radiogroup" aria-label="發給誰">
                                        {(['All', 'Segment'] as const).map((a) => (
                                            <button
                                                key={a}
                                                type="button"
                                                role="radio"
                                                aria-checked={form.audience === a}
                                                className={`px-3 py-1.5 text-sm rounded ${form.audience === a ? 'bg-primary text-primary-foreground' : 'hover:bg-muted'}`}
                                                onClick={() => set({ audience: a })}
                                            >
                                                {a === 'All' ? '全部好友' : '某個分眾'}
                                            </button>
                                        ))}
                                    </div>
                                    {form.audience === 'Segment' &&
                                        (segments.length === 0 ? (
                                            <span className="text-sm text-muted-foreground">
                                                還沒有分眾，先到
                                                <Link to="/segments" className="underline underline-offset-2 mx-1">
                                                    分眾
                                                </Link>
                                                建一個。
                                            </span>
                                        ) : (
                                            <Select value={form.segmentId ?? ''} onValueChange={(v) => set({ segmentId: v })}>
                                                <SelectTrigger className="w-56" aria-label="選擇分眾">
                                                    <SelectValue placeholder="選擇分眾" />
                                                </SelectTrigger>
                                                <SelectContent>
                                                    {segments.map((s) => (
                                                        <SelectItem key={s.id} value={s.id}>
                                                            {s.name}（{formatNumber(s.count)} 位）
                                                        </SelectItem>
                                                    ))}
                                                </SelectContent>
                                            </Select>
                                        ))}
                                </div>
                                {estimate && (
                                    <p className="text-sm text-muted-foreground">
                                        目前{estimate.approximate ? '大約' : ''} <span className="font-medium text-foreground tabular-nums">{formatNumber(estimate.count)}</span> 位
                                        {form.audience === 'Segment' && `：${estimate.summary}`}
                                        {form.audience === 'All' && '（以名單上追蹤中的好友估計，實際以 LINE 為準）'}
                                    </p>
                                )}
                            </div>

                            <div className="flex items-start justify-between gap-4">
                                <div>
                                    <Label htmlFor="track-clicks">追蹤點擊</Label>
                                    <p className="text-xs text-muted-foreground mt-0.5">把訊息裡的網址換成短網址，算出有多少人點。好友點了一樣會打開原本的網址。</p>
                                </div>
                                <Switch
                                    id="track-clicks"
                                    checked={form.trackClicks}
                                    onCheckedChange={(v) => set({ trackClicks: v, clickTagId: v ? form.clickTagId : null })}
                                />
                            </div>

                            {form.trackClicks && (
                                <div className="space-y-1.5 rounded-md border p-3">
                                    <Label htmlFor="click-tag">點了連結的人，自動貼上標籤（可以不選）</Label>
                                    <Select value={form.clickTagId ?? NO_TAG} onValueChange={(v) => set({ clickTagId: v === NO_TAG ? null : v })}>
                                        <SelectTrigger id="click-tag" className="w-full sm:w-72">
                                            <SelectValue />
                                        </SelectTrigger>
                                        <SelectContent>
                                            <SelectItem value={NO_TAG}>不貼標籤（只算點擊次數）</SelectItem>
                                            {tags.map((t) => (
                                                <SelectItem key={t.id} value={t.id}>
                                                    {t.name}
                                                </SelectItem>
                                            ))}
                                        </SelectContent>
                                    </Select>
                                    <p className="text-xs text-muted-foreground">
                                        {form.clickTagId
                                            ? `每位好友會拿到自己的連結，才知道是誰點的（費用一樣，一人算 1 則）。${
                                                form.audience === 'All' ? '發給全部好友時，只會發給名單上追蹤中的好友。' : ''
                                            }之後可以用這個標籤做分眾，再發一次給有興趣的人。`
                                            : '例如選「對優惠有興趣」，之後就能只推給點過的人。'}
                                    </p>
                                </div>
                            )}
                        </CardContent>
                    </Card>

                    <div className="space-y-3">
                        <div className="flex items-baseline justify-between">
                            <h2 className="font-semibold">訊息內容</h2>
                            <span className="text-xs text-muted-foreground">
                                {form.messages.length} / {LIMITS.messages} 則（一起送出，算 1 則的費用）
                            </span>
                        </div>
                        {form.messages.map((m, i) => (
                            <MessageEditor
                                key={i}
                                accountId={accountId}
                                index={i}
                                total={form.messages.length}
                                value={m}
                                onChange={(v) => setMessages((list) => list.map((x, k) => (k === i ? v : x)))}
                                onMove={(d) =>
                                    setMessages((list) => {
                                        const next = [...list];
                                        [next[i], next[i + d]] = [next[i + d], next[i]];
                                        return next;
                                    })
                                }
                                onRemove={() => setMessages((list) => list.filter((_, k) => k !== i))}
                            />
                        ))}
                        {form.messages.length < LIMITS.messages && (
                            <div className="flex flex-wrap items-center gap-2 rounded-lg border border-dashed p-3">
                                <span className="text-sm text-muted-foreground mr-1">加一則：</span>
                                {ADD_BUTTONS.map(({ type, label, icon: Icon }) => (
                                    <Button key={type} variant="outline" size="sm" onClick={() => setMessages((list) => [...list, newMessage(type)])}>
                                        <Icon className="h-4 w-4" />
                                        {label}
                                    </Button>
                                ))}
                            </div>
                        )}
                    </div>
                </div>

                <div className="lg:sticky lg:top-6 self-start space-y-2">
                    <p className="text-sm font-medium">預覽</p>
                    <LinePreview accountName={accountName} messages={form.messages} />
                </div>
            </div>

            {dialog === 'send' && (
                <SendDialog
                    open
                    audienceLabel={audienceLabel}
                    estimate={estimate ?? undefined}
                    quota={quota ?? undefined}
                    pending={actions.save.isPending || actions.schedule.isPending}
                    onCancel={() => setDialog(null)}
                    onConfirm={send}
                />
            )}
            {dialog === 'test' && <TestSendDialog accountId={accountId} messages={form.messages} onClose={() => setDialog(null)} />}
            <ConfirmDialog
                open={dialog === 'delete'}
                title={`刪除「${form.name || broadcast.name}」？`}
                pending={actions.remove.isPending}
                onCancel={() => setDialog(null)}
                onConfirm={() =>
                    actions.remove.mutate(broadcast.id, {
                        onSuccess: () => {
                            toast.success('已刪除草稿');
                            navigate('/broadcasts');
                        },
                    })
                }
            >
                <p>草稿還沒發出去，刪掉不會影響好友。</p>
            </ConfirmDialog>
        </div>
    );
}

// ---------- 結果頁（預約、發送中、已發送） ----------

function BroadcastResult({ accountId, accountName, detail }: { accountId: string; accountName: string; detail: BroadcastDetail }) {
    const navigate = useNavigate();
    const b = detail.broadcast;
    const actions = useBroadcastActions(accountId);
    const [dialog, setDialog] = useState<'cancel' | 'delete' | null>(null);

    const duplicate = () =>
        actions.duplicate.mutate(b.id, {
            onSuccess: (res) => {
                toast.success('已複製成新的草稿');
                if (res.data) navigate(`/broadcasts/${res.data.id}`);
            },
        });

    return (
        <div className="p-6 max-w-6xl mx-auto space-y-4">
            <BackLink />
            <div className="flex flex-wrap items-center justify-between gap-3">
                <div className="flex items-center gap-2 min-w-0">
                    <h1 className="text-2xl font-bold truncate">{b.name}</h1>
                    <BroadcastStatusBadge broadcast={b} />
                </div>
                <div className="flex flex-wrap gap-2">
                    {b.status === 'Scheduled' && (
                        <Button variant="outline" size="sm" onClick={() => setDialog('cancel')}>
                            <XCircle className="h-4 w-4" />
                            取消預約
                        </Button>
                    )}
                    <Button variant="outline" size="sm" disabled={actions.duplicate.isPending} onClick={duplicate}>
                        <Copy className="h-4 w-4" />
                        複製成新草稿
                    </Button>
                    {(b.status === 'Sent' || b.status === 'Failed') && (
                        <Button variant="ghost" size="sm" onClick={() => setDialog('delete')}>
                            <Trash2 className="h-4 w-4" />
                            刪除紀錄
                        </Button>
                    )}
                </div>
            </div>

            <div className="grid gap-6 lg:grid-cols-[1fr_320px]">
                <div className="space-y-6 min-w-0">
                    {b.status === 'Scheduled' && (
                        <Notice tone="info">
                            會在 <span className="font-medium">{formatDateTime(b.scheduledAt)}</span> 自動發送給{audienceText(b)}。要修改內容，請先「取消預約」（會變回草稿）。
                        </Notice>
                    )}
                    {b.status === 'Sending' && (
                        <Notice tone="info">
                            <span className="inline-flex items-center gap-2">
                                <Loader2 className="h-4 w-4 animate-spin" />
                                正在發送{detail.batches > 1 && `（第 ${detail.batchesDone} / ${detail.batches} 批，每批最多 500 位）`}
                                {b.lastError && `：${b.lastError}`}
                            </span>
                        </Notice>
                    )}
                    {b.lastError && b.status !== 'Sending' && (
                        <Notice tone={b.status === 'Failed' ? 'error' : 'warning'}>
                            {b.status === 'Failed' ? '沒有發送成功：' : `有 ${formatNumber(b.failedCount)} 位沒送到：`}
                            {b.lastError}
                        </Notice>
                    )}

                    {b.status !== 'Scheduled' && (
                        <div className="grid grid-cols-2 sm:grid-cols-4 gap-3">
                            <Stat label="收件人" value={formatNumber(b.recipientCount)} note={b.audience === 'All' ? '名單上的追蹤中好友' : '發送當下符合分眾的人'} />
                            <Stat label="已送出" value={formatNumber(b.sentCount)} />
                            <Stat label="沒送出" value={formatNumber(b.failedCount)} />
                            <Stat
                                label="點擊"
                                value={b.trackClicks ? formatNumber(b.clicks) : '—'}
                                note={
                                    !b.trackClicks
                                        ? '這則沒有追蹤點擊'
                                        : b.clickers > 0
                                            ? `${formatNumber(b.clickers)} 位點過（${clickRate(b.clickers, b.sentCount)}）`
                                            : `點擊率 ${clickRate(b.clicks, b.sentCount)}`
                                }
                            />
                        </div>
                    )}

                    <Card>
                        <CardHeader className="pb-3">
                            <CardTitle className="text-base">發送資訊</CardTitle>
                        </CardHeader>
                        <CardContent>
                            <dl className="grid grid-cols-[6rem_1fr] gap-y-2 text-sm">
                                <dt className="text-muted-foreground">對象</dt>
                                <dd>{audienceText(b)}</dd>
                                {b.clickTag && (
                                    <>
                                        <dt className="text-muted-foreground">點了就貼</dt>
                                        <dd className="flex flex-wrap items-center gap-2">
                                            <TagChip tag={b.clickTag} />
                                            {b.clickers > 0 && (
                                                <Link to={`/friends?tag=${b.clickTag.id}`} className="text-xs underline underline-offset-2 text-muted-foreground">
                                                    看有這個標籤的好友
                                                </Link>
                                            )}
                                        </dd>
                                    </>
                                )}
                                <dt className="text-muted-foreground">建立</dt>
                                <dd>
                                    {formatDateTime(b.createdAt)}
                                    {b.createdBy && `・${b.createdBy}`}
                                </dd>
                                <dt className="text-muted-foreground">{b.status === 'Scheduled' ? '預約時間' : '開始發送'}</dt>
                                <dd>{formatDateTime(b.status === 'Scheduled' ? b.scheduledAt : b.startedAt)}</dd>
                                {b.completedAt && (
                                    <>
                                        <dt className="text-muted-foreground">完成</dt>
                                        <dd>{formatDateTime(b.completedAt)}</dd>
                                    </>
                                )}
                            </dl>
                        </CardContent>
                    </Card>

                    {b.trackClicks && b.status !== 'Scheduled' && (
                        <Card>
                            <CardHeader className="pb-3">
                                <CardTitle className="text-base">連結點擊</CardTitle>
                                <CardDescription>
                                    好友每點一次算一次（同一個人點兩次算兩次）；LINE 產生網址預覽時的讀取不算。
                                    {b.clickTag && '「人數」是點過的人（同一個人只算一位；好友把訊息轉傳給別人，別人點了也算在原本那位身上）。'}
                                </CardDescription>
                            </CardHeader>
                            <CardContent>
                                {detail.links.length === 0 ? (
                                    <p className="text-sm text-muted-foreground">這則推播裡沒有網址。</p>
                                ) : (
                                    <Table>
                                        <TableHeader>
                                            <TableRow>
                                                <TableHead>網址</TableHead>
                                                <TableHead className="text-right">點擊</TableHead>
                                                {b.clickTag && <TableHead className="text-right">人數</TableHead>}
                                                <TableHead>最後一次</TableHead>
                                            </TableRow>
                                        </TableHeader>
                                        <TableBody>
                                            {detail.links.map((l) => (
                                                <TableRow key={l.shortUrl}>
                                                    <TableCell className="max-w-80">
                                                        <a href={l.url} target="_blank" rel="noreferrer noopener" className="block truncate hover:underline">
                                                            {l.url}
                                                        </a>
                                                        <span className="text-xs text-muted-foreground">{l.shortUrl}</span>
                                                    </TableCell>
                                                    <TableCell className="text-right tabular-nums">{formatNumber(l.clicks)}</TableCell>
                                                    {b.clickTag && <TableCell className="text-right tabular-nums">{formatNumber(l.clickers)}</TableCell>}
                                                    <TableCell className="text-sm text-muted-foreground whitespace-nowrap">{formatDateTime(l.lastClickedAt)}</TableCell>
                                                </TableRow>
                                            ))}
                                        </TableBody>
                                    </Table>
                                )}
                            </CardContent>
                        </Card>
                    )}
                </div>

                <div className="lg:sticky lg:top-6 self-start space-y-2">
                    <p className="text-sm font-medium">內容</p>
                    <LinePreview accountName={accountName} messages={b.messages} />
                </div>
            </div>

            <ConfirmDialog
                open={dialog === 'cancel'}
                title="取消預約？"
                confirmText="取消預約"
                pending={actions.cancel.isPending}
                onCancel={() => setDialog(null)}
                onConfirm={() =>
                    actions.cancel.mutate(b.id, {
                        onSuccess: () => {
                            toast.success('已取消預約，變回草稿');
                            setDialog(null);
                        },
                        onError: () => setDialog(null),
                    })
                }
            >
                <p>這則推播會變回草稿，不會發送。之後可以修改再重新預約。</p>
            </ConfirmDialog>
            <ConfirmDialog
                open={dialog === 'delete'}
                title={`刪除「${b.name}」的紀錄？`}
                pending={actions.remove.isPending}
                onCancel={() => setDialog(null)}
                onConfirm={() =>
                    actions.remove.mutate(b.id, {
                        onSuccess: () => {
                            toast.success('已刪除');
                            navigate('/broadcasts');
                        },
                    })
                }
            >
                <p>好友已經收到的訊息不會被收回，只是這裡的紀錄和點擊數據會一起刪掉，追蹤連結也會失效。</p>
            </ConfirmDialog>
        </div>
    );
}

function Stat({ label, value, note }: { label: string; value: string; note?: string }) {
    return (
        <div className="rounded-lg border bg-card p-3">
            <p className="text-xs text-muted-foreground">{label}</p>
            <p className="text-2xl font-semibold tabular-nums mt-0.5">{value}</p>
            {note && <p className="text-xs text-muted-foreground mt-0.5">{note}</p>}
        </div>
    );
}

function Notice({ tone, children }: { tone: 'info' | 'warning' | 'error'; children: ReactNode }) {
    const styles = {
        info: 'border-blue-200 bg-blue-50 text-blue-900 dark:border-blue-900 dark:bg-blue-950 dark:text-blue-100',
        warning: 'border-amber-300 bg-amber-50 text-amber-900 dark:border-amber-900 dark:bg-amber-950 dark:text-amber-100',
        error: 'border-red-300 bg-red-50 text-red-900 dark:border-red-900 dark:bg-red-950 dark:text-red-100',
    }[tone];
    return (
        <div className={`flex gap-2 rounded-md border p-3 text-sm ${styles}`}>
            {tone !== 'info' && <AlertTriangle className="h-4 w-4 shrink-0 mt-0.5" />}
            <div>{children}</div>
        </div>
    );
}
