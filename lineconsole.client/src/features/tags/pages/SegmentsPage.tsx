import { ArrowDown, ArrowRight, ArrowUp, Loader2, Pencil, Plus, RefreshCw, Trash2, UsersRound } from 'lucide-react';
import { useEffect, useMemo, useState } from 'react';
import { Link } from 'react-router-dom';
import { toast } from 'sonner';

import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Dialog, DialogContent, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/components/ui/select';
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table';
import { useCurrentAccount } from '@/features/accounts/stores/currentAccount';
import { formatDateTime, formatNumber } from '@/features/friends/utils/format';
import { useRichMenuList } from '@/features/richMenu/api/useRichMenuQuery';
import { errorMessageOf } from '@/libs/http/axiosClient';

import {
    emptyConditions,
    type Segment,
    type SegmentConditions,
    type SegmentMenuStatus,
    type Tag,
    useDeleteSegment,
    useSaveSegment,
    useSegmentMenuActions,
    useSegmentMenus,
    useSegmentPreview,
    useSegments,
    useTags,
} from '../api/tagsAPI';
import ConfirmDialog from '../components/ConfirmDialog';
import NoAccount from '../components/NoAccount';
import { TagPicker } from '../components/TagChip';

/**
 * 分眾：用標籤組合出「一群人」，例如「VIP 或常客」、「對優惠有興趣、還不是常客」。
 * 下面可以設定不同分眾看不同的圖文選單；之後的推播也會用分眾選對象。
 */
export default function SegmentsPage() {
    const account = useCurrentAccount();
    const accountId = account?.id ?? '';
    const { data: segments = [], isLoading } = useSegments(accountId);
    const { data: tags = [] } = useTags(accountId);
    const [editing, setEditing] = useState<Segment | 'new' | null>(null);
    const [deleting, setDeleting] = useState<Segment | null>(null);
    const remove = useDeleteSegment(accountId);

    if (!account) return <NoAccount title="分眾" />;

    return (
        <div className="p-6 space-y-6 max-w-5xl mx-auto">
            <div>
                <h1 className="text-2xl font-bold">分眾</h1>
                <p className="text-sm text-muted-foreground mt-1">
                    用<Link to="/tags" className="underline underline-offset-2">標籤</Link>組合出一群人，給他們看不同的圖文選單。人數只算目前還在追蹤的好友，好友的標籤一變就自動重算。
                </p>
            </div>

            <Card>
                <CardHeader className="flex flex-row items-start justify-between gap-4">
                    <div className="space-y-1.5">
                        <CardTitle className="text-base">分眾列表</CardTitle>
                        <CardDescription>例如「VIP 或常客」、「對優惠有興趣、還不是常客」、「最近 7 天加入」。</CardDescription>
                    </div>
                    <Button size="sm" onClick={() => setEditing('new')}>
                        <Plus className="h-4 w-4" />
                        新增分眾
                    </Button>
                </CardHeader>
                <CardContent>
                    {isLoading ? (
                        <p className="text-sm text-muted-foreground">載入中...</p>
                    ) : segments.length === 0 ? (
                        <p className="py-8 text-center text-sm text-muted-foreground">還沒有分眾。{tags.length === 0 && '先到「標籤」新增幾個標籤，再回來組合。'}</p>
                    ) : (
                        <Table>
                            <TableHeader>
                                <TableRow>
                                    <TableHead>名稱</TableHead>
                                    <TableHead>條件</TableHead>
                                    <TableHead className="text-right">符合人數</TableHead>
                                    <TableHead className="w-24" />
                                </TableRow>
                            </TableHeader>
                            <TableBody>
                                {segments.map((s) => (
                                    <TableRow key={s.id}>
                                        <TableCell className="font-medium">{s.name}</TableCell>
                                        <TableCell className="whitespace-normal text-sm text-muted-foreground">{s.summary}</TableCell>
                                        <TableCell className="text-right tabular-nums">{formatNumber(s.count)}</TableCell>
                                        <TableCell>
                                            <div className="flex justify-end gap-1">
                                                <Button variant="ghost" size="icon" aria-label={`編輯「${s.name}」`} onClick={() => setEditing(s)}>
                                                    <Pencil className="h-4 w-4" />
                                                </Button>
                                                <Button
                                                    variant="ghost"
                                                    size="icon"
                                                    aria-label={`刪除「${s.name}」`}
                                                    disabled={s.usedByMenuRule}
                                                    title={s.usedByMenuRule ? '下面的圖文選單規則還在用，先刪掉那條規則' : undefined}
                                                    onClick={() => setDeleting(s)}
                                                >
                                                    <Trash2 className="h-4 w-4" />
                                                </Button>
                                            </div>
                                        </TableCell>
                                    </TableRow>
                                ))}
                            </TableBody>
                        </Table>
                    )}
                </CardContent>
            </Card>

            <SegmentMenusCard accountId={accountId} segments={segments} />

            {editing && <SegmentDialog accountId={accountId} tags={tags} segment={editing === 'new' ? null : editing} onClose={() => setEditing(null)} />}

            <ConfirmDialog
                open={!!deleting}
                title={`刪除分眾「${deleting?.name}」？`}
                pending={remove.isPending}
                onCancel={() => setDeleting(null)}
                onConfirm={() =>
                    deleting &&
                    remove.mutate(deleting.id, {
                        onSuccess: () => {
                            toast.success('已刪除分眾');
                            setDeleting(null);
                        },
                    })
                }
            >
                <p>只會刪掉這個條件組合，好友和標籤都不受影響。</p>
            </ConfirmDialog>
        </div>
    );
}

/** 打字、勾選停一下才重算人數 */
function useDebounced<T>(value: T, ms = 400) {
    const [debounced, setDebounced] = useState(value);
    useEffect(() => {
        const t = setTimeout(() => setDebounced(value), ms);
        return () => clearTimeout(t);
    }, [value, ms]);
    return debounced;
}

type Group = 'allOf' | 'anyOf' | 'noneOf';
const GROUPS: { key: Group; label: string; hint: string }[] = [
    { key: 'anyOf', label: '有其中一個', hint: '選幾個標籤，好友有任何一個就算（例如 VIP 或常客）' },
    { key: 'allOf', label: '全部都要有', hint: '選的標籤好友每一個都要有' },
    { key: 'noneOf', label: '排除', hint: '有這些標籤的人不算（例如排除已經是常客的人）' },
];
const GROUP_NAMES: Record<Group, string> = { allOf: '全部都要有', anyOf: '有其中一個', noneOf: '排除' };

function SegmentDialog({ accountId, tags, segment, onClose }: { accountId: string; tags: Tag[]; segment: Segment | null; onClose: () => void }) {
    const [name, setName] = useState(segment?.name ?? '');
    const [conditions, setConditions] = useState<SegmentConditions>(() => ({ ...emptyConditions(), ...segment?.conditions }));
    const [daysText, setDaysText] = useState(segment?.conditions.followedWithinDays?.toString() ?? '');
    const save = useSaveSegment(accountId);

    const days = daysText.trim() === '' ? null : Number(daysText);
    const daysValid = days === null || (Number.isInteger(days) && days >= 1 && days <= 3650);
    const current = useMemo(() => ({ ...conditions, followedWithinDays: daysValid ? days : null }), [conditions, days, daysValid]);
    const debounced = useDebounced(current);
    const preview = useSegmentPreview(accountId, debounced, true);

    // 同一個標籤只能放在一組
    const disabledFor = (group: Group) => {
        const map: Record<string, string> = {};
        for (const other of GROUPS) {
            if (other.key === group) continue;
            for (const id of conditions[other.key]) map[id] = `已在「${GROUP_NAMES[other.key]}」`;
        }
        return map;
    };

    const submit = (e: React.FormEvent) => {
        e.preventDefault();
        if (!name.trim()) {
            toast.warning('請輸入分眾名稱');
            return;
        }
        if (!daysValid) {
            toast.warning('加入天數請填 1 到 3650');
            return;
        }
        save.mutate(
            { id: segment?.id, input: { name: name.trim(), conditions: current } },
            {
                onSuccess: () => {
                    toast.success(segment ? '已更新分眾' : '已新增分眾');
                    onClose();
                },
            },
        );
    };

    return (
        <Dialog open onOpenChange={(o) => !o && onClose()}>
            <DialogContent className="max-w-2xl max-h-[90vh] overflow-y-auto">
                <DialogHeader>
                    <DialogTitle>{segment ? '編輯分眾' : '新增分眾'}</DialogTitle>
                </DialogHeader>
                <form onSubmit={submit} className="space-y-5">
                    <div className="space-y-1.5">
                        <Label htmlFor="segment-name">名稱</Label>
                        <Input id="segment-name" value={name} onChange={(e) => setName(e.target.value)} maxLength={50} placeholder="例如：VIP 與常客" autoFocus />
                    </div>

                    <div className="space-y-3">
                        <p className="text-sm font-medium">條件（下面全部都要符合；沒填的不限制）</p>
                        {tags.length === 0 && <p className="text-sm text-muted-foreground">還沒有標籤，只能用加入天數。</p>}
                        {tags.length > 0 &&
                            GROUPS.map((g) => (
                                <div key={g.key} className="grid gap-1.5 sm:grid-cols-[8rem_1fr] sm:items-start">
                                    <Label htmlFor={`segment-${g.key}`} className="sm:pt-2.5">
                                        {g.label}
                                    </Label>
                                    <div className="space-y-1">
                                        <TagPicker
                                            id={`segment-${g.key}`}
                                            aria-label={g.label}
                                            tags={tags}
                                            value={conditions[g.key]}
                                            disabled={disabledFor(g.key)}
                                            onChange={(ids) => setConditions((c) => ({ ...c, [g.key]: ids }))}
                                        />
                                        <p className="text-xs text-muted-foreground">{g.hint}</p>
                                    </div>
                                </div>
                            ))}
                        <div className="grid gap-1.5 sm:grid-cols-[8rem_1fr] sm:items-center">
                            <Label htmlFor="segment-days">最近加入</Label>
                            <div className="flex items-center gap-2 text-sm">
                                <Input
                                    id="segment-days"
                                    inputMode="numeric"
                                    value={daysText}
                                    onChange={(e) => setDaysText(e.target.value.replace(/[^\d]/g, ''))}
                                    className="w-24"
                                    placeholder="不限"
                                    aria-invalid={!daysValid}
                                />
                                <span className="text-muted-foreground">天內加入好友（含解除封鎖）</span>
                            </div>
                        </div>
                    </div>

                    <div className="rounded-lg border bg-muted/40 p-4 text-sm" aria-live="polite">
                        {preview.isError ? (
                            <p className="text-red-600 dark:text-red-400">{errorMessageOf(preview.error) ?? '條件有問題，請檢查'}</p>
                        ) : !preview.data ? (
                            <p className="text-muted-foreground">計算中...</p>
                        ) : (
                            <div className={preview.isFetching ? 'opacity-70 transition-opacity' : ''}>
                                <div className="flex items-baseline gap-2">
                                    <UsersRound className="h-4 w-4 self-center text-muted-foreground" />
                                    <span>目前符合</span>
                                    <span className="text-xl font-semibold tabular-nums">{formatNumber(preview.data.count)}</span>
                                    <span>位好友</span>
                                </div>
                                <p className="mt-1 text-muted-foreground">{preview.data.summary}</p>
                                {preview.data.sample.length > 0 && (
                                    <p className="mt-2 text-xs text-muted-foreground">
                                        例如：{preview.data.sample.map((f) => f.displayName ?? '（未取得名稱）').join('、')}
                                        {preview.data.count > preview.data.sample.length && ' …'}
                                    </p>
                                )}
                            </div>
                        )}
                    </div>

                    <div className="flex justify-end gap-2">
                        <Button type="button" variant="outline" onClick={onClose}>
                            取消
                        </Button>
                        <Button type="submit" disabled={save.isPending}>
                            儲存
                        </Button>
                    </div>
                </form>
            </DialogContent>
        </Dialog>
    );
}

// ---------- 依分眾顯示不同圖文選單 ----------

function SegmentMenusCard({ accountId, segments }: { accountId: string; segments: Segment[] }) {
    const { data: status } = useSegmentMenus(accountId);
    const actions = useSegmentMenuActions(accountId);
    const [adding, setAdding] = useState(false);
    const [deleting, setDeleting] = useState<string | null>(null);
    const rules = status?.rules ?? [];

    const move = (index: number, delta: number) => {
        const ids = rules.map((r) => r.id);
        const [id] = ids.splice(index, 1);
        ids.splice(index + delta, 0, id);
        actions.reorder.mutate(ids, { onSuccess: () => toast.success('已調整順序，正在重新套用') });
    };

    return (
        <Card>
            <CardHeader className="flex flex-row items-start justify-between gap-4">
                <div className="space-y-1.5">
                    <CardTitle className="text-base">依分眾顯示不同圖文選單</CardTitle>
                    <CardDescription>
                        好友符合某個分眾，就看到指定的選單；同時符合好幾條，用排在最上面的。都不符合的人看預設選單（含排程切換）。
                        好友的標籤變了，系統會自動幫他換選單。
                    </CardDescription>
                </div>
                <Button size="sm" variant="outline" disabled={segments.length === 0} onClick={() => setAdding(true)}>
                    <Plus className="h-4 w-4" />
                    新增規則
                </Button>
            </CardHeader>
            <CardContent className="space-y-4">
                {rules.length === 0 ? (
                    <p className="py-6 text-center text-sm text-muted-foreground">
                        {segments.length === 0 ? '先新增分眾，才能設定。' : '還沒有規則：所有好友都看預設選單。'}
                    </p>
                ) : (
                    <ol className="divide-y rounded-md border">
                        {rules.map((r, i) => (
                            <li key={r.id} className="flex flex-wrap items-center gap-3 px-4 py-3">
                                <span className="flex h-6 w-6 shrink-0 items-center justify-center rounded-full bg-muted text-xs font-medium tabular-nums">{i + 1}</span>
                                <div className="flex min-w-0 flex-1 flex-wrap items-center gap-2 text-sm">
                                    <span className="font-medium">{r.segmentName}</span>
                                    <span className="text-muted-foreground">（{formatNumber(r.segmentCount)} 位）</span>
                                    <ArrowRight className="h-4 w-4 shrink-0 text-muted-foreground" aria-label="看到" />
                                    <span className="font-medium">{r.richMenuName}</span>
                                    <span className="text-xs text-muted-foreground">{formatNumber(r.applied)} 位正在看這個選單</span>
                                </div>
                                <div className="flex items-center gap-1">
                                    <Button variant="ghost" size="icon" aria-label="往上移" disabled={i === 0 || actions.reorder.isPending} onClick={() => move(i, -1)}>
                                        <ArrowUp className="h-4 w-4" />
                                    </Button>
                                    <Button
                                        variant="ghost"
                                        size="icon"
                                        aria-label="往下移"
                                        disabled={i === rules.length - 1 || actions.reorder.isPending}
                                        onClick={() => move(i, 1)}
                                    >
                                        <ArrowDown className="h-4 w-4" />
                                    </Button>
                                    <Button variant="ghost" size="icon" aria-label="刪除規則" onClick={() => setDeleting(r.id)}>
                                        <Trash2 className="h-4 w-4" />
                                    </Button>
                                </div>
                            </li>
                        ))}
                    </ol>
                )}

                {status && <SyncStatus status={status} pending={actions.sync.isPending} onSync={() => actions.sync.mutate(undefined, { onSuccess: () => toast.success('開始重新套用') })} />}
            </CardContent>

            {adding && <AddMenuRuleDialog accountId={accountId} segments={segments} onClose={() => setAdding(false)} />}

            <ConfirmDialog
                open={!!deleting}
                title="刪除這條規則？"
                pending={actions.remove.isPending}
                onCancel={() => setDeleting(null)}
                onConfirm={() =>
                    deleting &&
                    actions.remove.mutate(deleting, {
                        onSuccess: () => {
                            toast.success('已刪除規則，正在重新套用');
                            setDeleting(null);
                        },
                    })
                }
            >
                <p>這群人會改看下一條符合的規則；都不符合就回到預設選單。</p>
            </ConfirmDialog>
        </Card>
    );
}

function SyncStatus({ status, pending, onSync }: { status: SegmentMenuStatus; pending: boolean; onSync: () => void }) {
    const job = status.lastSync;
    const p = status.progress;
    const running = job?.status === 'pending' || job?.status === 'running';

    let text: React.ReactNode = '還沒有套用過。';
    if (running) {
        text = (
            <span className="inline-flex items-center gap-2">
                <Loader2 className="h-4 w-4 animate-spin" />
                正在套用到 LINE…{p && `已處理 ${formatNumber(p.linked + p.unlinked + p.unchanged)} / ${formatNumber(p.following)} 位`}
            </span>
        );
    } else if (job?.status === 'succeeded') {
        text = `上次套用：${formatDateTime(job.completedAt)}${p ? `・換選單 ${formatNumber(p.linked)} 位、回到預設 ${formatNumber(p.unlinked)} 位、不用變 ${formatNumber(p.unchanged)} 位` : ''}`;
    } else if (job?.status === 'failed') {
        text = <span className="text-red-600 dark:text-red-400">上次套用失敗：{job.lastError ?? '原因不明'}。可以按「重新套用」再試一次。</span>;
    }

    return (
        <div className="flex flex-wrap items-center justify-between gap-3 rounded-md bg-muted/40 px-4 py-3 text-sm">
            <span className="text-muted-foreground">{text}</span>
            <Button size="sm" variant="outline" disabled={running || pending} onClick={onSync}>
                <RefreshCw className="h-4 w-4" />
                重新套用
            </Button>
        </div>
    );
}

function AddMenuRuleDialog({ accountId, segments, onClose }: { accountId: string; segments: Segment[]; onClose: () => void }) {
    const [segmentId, setSegmentId] = useState('');
    const [richMenuId, setRichMenuId] = useState('');
    const { data: menus, isLoading } = useRichMenuList(accountId);
    const menuList = menus?.data ?? [];
    const { create } = useSegmentMenuActions(accountId);

    const submit = (e: React.FormEvent) => {
        e.preventDefault();
        if (!segmentId || !richMenuId) {
            toast.warning('請選擇分眾和圖文選單');
            return;
        }
        create.mutate(
            { segmentId, richMenuId },
            {
                onSuccess: () => {
                    toast.success('已新增規則，正在套用到 LINE');
                    onClose();
                },
            },
        );
    };

    return (
        <Dialog open onOpenChange={(o) => !o && onClose()}>
            <DialogContent className="max-w-md">
                <DialogHeader>
                    <DialogTitle>新增圖文選單規則</DialogTitle>
                </DialogHeader>
                <form onSubmit={submit} className="space-y-4">
                    <div className="space-y-1.5">
                        <Label>符合這個分眾的好友</Label>
                        <Select value={segmentId} onValueChange={setSegmentId}>
                            <SelectTrigger className="w-full" aria-label="分眾">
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
                    </div>
                    <div className="space-y-1.5">
                        <Label>就看到這個圖文選單</Label>
                        <Select value={richMenuId} onValueChange={setRichMenuId} disabled={isLoading}>
                            <SelectTrigger className="w-full" aria-label="圖文選單">
                                <SelectValue placeholder={isLoading ? '載入中...' : '選擇圖文選單'} />
                            </SelectTrigger>
                            <SelectContent>
                                {menuList.map((m) => (
                                    <SelectItem key={m.richMenuId} value={m.richMenuId}>
                                        {m.name}
                                        {m.selected && '（目前的預設）'}
                                    </SelectItem>
                                ))}
                            </SelectContent>
                        </Select>
                        {!isLoading && menuList.length === 0 && (
                            <p className="text-xs text-muted-foreground">
                                還沒有圖文選單，先到<Link to="/rich-menu" className="underline underline-offset-2">圖文選單</Link>建立一個。
                            </p>
                        )}
                    </div>
                    <p className="text-xs text-muted-foreground">新的規則排在最後面。儲存後系統會在背景把選單套用到符合的好友，人多的話要等一下。</p>
                    <div className="flex justify-end gap-2">
                        <Button type="button" variant="outline" onClick={onClose}>
                            取消
                        </Button>
                        <Button type="submit" disabled={create.isPending}>
                            儲存
                        </Button>
                    </div>
                </form>
            </DialogContent>
        </Dialog>
    );
}
