import { ArrowRight, Pencil, Plus, Trash2, Zap } from 'lucide-react';
import { useState } from 'react';
import { Link } from 'react-router-dom';
import { toast } from 'sonner';

import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Dialog, DialogContent, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/components/ui/select';
import { Switch } from '@/components/ui/switch';
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table';
import { useCurrentAccount } from '@/features/accounts/stores/currentAccount';
import { formatNumber } from '@/features/friends/utils/format';
import { cn } from '@/libs/ui/utils';

import {
    type AutoTagTrigger,
    type KeywordMatch,
    type SaveTagRuleInput,
    type Tag,
    TAG_COLORS,
    type TagColor,
    type TagRule,
    useDeleteTag,
    useDeleteTagRule,
    usePostbackOptions,
    useSaveTag,
    useSaveTagRule,
    useTagRules,
    useTags,
} from '../api/tagsAPI';
import ConfirmDialog from '../components/ConfirmDialog';
import NoAccount from '../components/NoAccount';
import { TagChip } from '../components/TagChip';
import { COLOR_NAMES, SWATCH } from '../components/tagColors';

const TRIGGER_TEXT: Record<AutoTagTrigger, string> = {
    Follow: '加入好友時',
    Postback: '點了圖文選單的某一格',
    Keyword: '傳了某個關鍵字',
};

/**
 * 標籤：替好友分類（常客、VIP、對優惠有興趣…）。
 * 可以手動貼（好友管理頁）、用 CSV 匯入，或用下面的「自動貼標籤」規則，
 * 貼好之後到「分眾」頁組合條件，給不同的人看不同的圖文選單、之後推播也用得到。
 */
export default function TagsPage() {
    const account = useCurrentAccount();
    const accountId = account?.id ?? '';
    const { data: tags = [], isLoading } = useTags(accountId);
    const [editing, setEditing] = useState<Tag | 'new' | null>(null);
    const [deleting, setDeleting] = useState<Tag | null>(null);
    const deleteTag = useDeleteTag(accountId);

    if (!account) return <NoAccount title="標籤" />;

    return (
        <div className="p-6 space-y-6 max-w-5xl mx-auto">
            <div>
                <h1 className="text-2xl font-bold">標籤</h1>
                <p className="text-sm text-muted-foreground mt-1">
                    替好友分類。可以在<Link to="/friends" className="underline underline-offset-2">好友管理</Link>手動貼、用 CSV 匯入，或設定下面的規則自動貼；
                    貼好後到<Link to="/segments" className="underline underline-offset-2">分眾</Link>組合條件。
                </p>
            </div>

            <Card>
                <CardHeader className="flex flex-row items-start justify-between gap-4">
                    <div className="space-y-1.5">
                        <CardTitle className="text-base">標籤列表</CardTitle>
                        <CardDescription>人數只算目前還在追蹤的好友。</CardDescription>
                    </div>
                    <Button size="sm" onClick={() => setEditing('new')}>
                        <Plus className="h-4 w-4" />
                        新增標籤
                    </Button>
                </CardHeader>
                <CardContent>
                    {isLoading ? (
                        <p className="text-sm text-muted-foreground">載入中...</p>
                    ) : tags.length === 0 ? (
                        <p className="py-8 text-center text-sm text-muted-foreground">還沒有標籤。先新增一個，例如「常客」、「VIP」。</p>
                    ) : (
                        <Table>
                            <TableHeader>
                                <TableRow>
                                    <TableHead>標籤</TableHead>
                                    <TableHead className="text-right">好友人數</TableHead>
                                    <TableHead className="text-right">自動貼標規則</TableHead>
                                    <TableHead className="w-24" />
                                </TableRow>
                            </TableHeader>
                            <TableBody>
                                {tags.map((t) => (
                                    <TableRow key={t.id}>
                                        <TableCell>
                                            <TagChip tag={t} />
                                        </TableCell>
                                        <TableCell className="text-right tabular-nums">
                                            <Link to={`/friends?tag=${t.id}`} className="underline-offset-2 hover:underline">
                                                {formatNumber(t.friendCount)}
                                            </Link>
                                        </TableCell>
                                        <TableCell className="text-right tabular-nums">{t.ruleCount || '—'}</TableCell>
                                        <TableCell>
                                            <div className="flex justify-end gap-1">
                                                <Button variant="ghost" size="icon" aria-label={`編輯「${t.name}」`} onClick={() => setEditing(t)}>
                                                    <Pencil className="h-4 w-4" />
                                                </Button>
                                                <Button variant="ghost" size="icon" aria-label={`刪除「${t.name}」`} onClick={() => setDeleting(t)}>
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

            <RulesCard accountId={accountId} tags={tags} />

            {editing && <TagDialog accountId={accountId} tag={editing === 'new' ? null : editing} onClose={() => setEditing(null)} />}

            <ConfirmDialog
                open={!!deleting}
                title={`刪除標籤「${deleting?.name}」？`}
                pending={deleteTag.isPending}
                onCancel={() => setDeleting(null)}
                onConfirm={() =>
                    deleting &&
                    deleteTag.mutate(deleting.id, {
                        onSuccess: () => {
                            toast.success('已刪除標籤');
                            setDeleting(null);
                        },
                    })
                }
            >
                <p>會從所有好友身上拿掉這個標籤{deleting && deleting.ruleCount > 0 && `，${deleting.ruleCount} 條自動貼標規則也會一起刪除`}。刪掉就無法復原。</p>
            </ConfirmDialog>
        </div>
    );
}

function TagDialog({ accountId, tag, onClose }: { accountId: string; tag: Tag | null; onClose: () => void }) {
    const [name, setName] = useState(tag?.name ?? '');
    const [color, setColor] = useState<TagColor>(tag?.color ?? 'green');
    const save = useSaveTag(accountId);

    const submit = (e: React.FormEvent) => {
        e.preventDefault();
        if (!name.trim()) {
            toast.warning('請輸入標籤名稱');
            return;
        }
        save.mutate(
            { id: tag?.id, input: { name: name.trim(), color } },
            {
                onSuccess: () => {
                    toast.success(tag ? '已更新標籤' : '已新增標籤');
                    onClose();
                },
            },
        );
    };

    return (
        <Dialog open onOpenChange={(o) => !o && onClose()}>
            <DialogContent className="max-w-md">
                <DialogHeader>
                    <DialogTitle>{tag ? '編輯標籤' : '新增標籤'}</DialogTitle>
                </DialogHeader>
                <form onSubmit={submit} className="space-y-4">
                    <div className="space-y-1.5">
                        <Label htmlFor="tag-name">名稱</Label>
                        <Input id="tag-name" value={name} onChange={(e) => setName(e.target.value)} maxLength={30} placeholder="例如：常客" autoFocus />
                    </div>
                    <div className="space-y-1.5">
                        <Label>顏色</Label>
                        <div className="flex flex-wrap gap-2" role="radiogroup" aria-label="顏色">
                            {TAG_COLORS.map((c) => (
                                <button
                                    key={c}
                                    type="button"
                                    role="radio"
                                    aria-checked={color === c}
                                    aria-label={COLOR_NAMES[c]}
                                    title={COLOR_NAMES[c]}
                                    onClick={() => setColor(c)}
                                    className={cn('h-7 w-7 rounded-full ring-offset-2 ring-offset-background', SWATCH[c], color === c && 'ring-2 ring-foreground')}
                                />
                            ))}
                        </div>
                    </div>
                    <div className="flex items-center gap-2 text-sm text-muted-foreground">
                        預覽：
                        <TagChip tag={{ id: '', name: name.trim() || '標籤名稱', color }} />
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

// ---------- 自動貼標籤 ----------

function RulesCard({ accountId, tags }: { accountId: string; tags: Tag[] }) {
    const { data: rules = [], isLoading } = useTagRules(accountId);
    const [editing, setEditing] = useState<TagRule | 'new' | null>(null);
    const [deleting, setDeleting] = useState<TagRule | null>(null);
    const save = useSaveTagRule(accountId);
    const remove = useDeleteTagRule(accountId);

    const toggle = (r: TagRule, enabled: boolean) =>
        save.mutate(
            { id: r.id, input: { tagId: r.tagId, trigger: r.trigger, value: r.value, match: r.match, enabled } },
            { onSuccess: () => toast.success(enabled ? '規則已啟用' : '規則已暫停') },
        );

    return (
        <Card>
            <CardHeader className="flex flex-row items-start justify-between gap-4">
                <div className="space-y-1.5">
                    <CardTitle className="flex items-center gap-2 text-base">
                        <Zap className="h-4 w-4" />
                        自動貼標籤
                    </CardTitle>
                    <CardDescription>好友做了某件事（加入、點圖文選單、傳關鍵字）就自動貼上標籤。只對設定之後發生的事有效。</CardDescription>
                </div>
                <Button size="sm" variant="outline" disabled={tags.length === 0} onClick={() => setEditing('new')}>
                    <Plus className="h-4 w-4" />
                    新增規則
                </Button>
            </CardHeader>
            <CardContent>
                {isLoading ? (
                    <p className="text-sm text-muted-foreground">載入中...</p>
                ) : rules.length === 0 ? (
                    <p className="py-6 text-center text-sm text-muted-foreground">
                        {tags.length === 0 ? '先新增標籤，才能設定自動貼標規則。' : '還沒有規則。例如：好友傳「訂位」就貼上「想訂位」。'}
                    </p>
                ) : (
                    <ul className="divide-y rounded-md border">
                        {rules.map((r) => (
                            <li key={r.id} className={cn('flex flex-wrap items-center gap-3 px-4 py-3', !r.enabled && 'opacity-60')}>
                                <div className="flex min-w-0 flex-1 flex-wrap items-center gap-2 text-sm">
                                    <span>{r.description}</span>
                                    <ArrowRight className="h-4 w-4 shrink-0 text-muted-foreground" aria-label="就貼上" />
                                    <TagChip tag={{ id: r.tagId, name: r.tagName, color: r.tagColor }} />
                                </div>
                                <div className="flex items-center gap-1">
                                    <Switch checked={r.enabled} onCheckedChange={(v) => toggle(r, v)} aria-label={r.enabled ? '暫停規則' : '啟用規則'} />
                                    <Button variant="ghost" size="icon" aria-label="編輯規則" onClick={() => setEditing(r)}>
                                        <Pencil className="h-4 w-4" />
                                    </Button>
                                    <Button variant="ghost" size="icon" aria-label="刪除規則" onClick={() => setDeleting(r)}>
                                        <Trash2 className="h-4 w-4" />
                                    </Button>
                                </div>
                            </li>
                        ))}
                    </ul>
                )}
            </CardContent>

            {editing && <RuleDialog accountId={accountId} tags={tags} rule={editing === 'new' ? null : editing} onClose={() => setEditing(null)} />}

            <ConfirmDialog
                open={!!deleting}
                title="刪除這條規則？"
                pending={remove.isPending}
                onCancel={() => setDeleting(null)}
                onConfirm={() =>
                    deleting &&
                    remove.mutate(deleting.id, {
                        onSuccess: () => {
                            toast.success('已刪除規則');
                            setDeleting(null);
                        },
                    })
                }
            >
                <p>已經貼上的標籤不會被拿掉，只是之後不會再自動貼。</p>
            </ConfirmDialog>
        </Card>
    );
}

function RuleDialog({ accountId, tags, rule, onClose }: { accountId: string; tags: Tag[]; rule: TagRule | null; onClose: () => void }) {
    const [trigger, setTrigger] = useState<AutoTagTrigger>(rule?.trigger ?? 'Keyword');
    const [value, setValue] = useState(rule?.value ?? '');
    const [match, setMatch] = useState<KeywordMatch>(rule?.match ?? 'Exact');
    const [tagId, setTagId] = useState(rule?.tagId ?? tags[0]?.id ?? '');
    const { data: options = [] } = usePostbackOptions(accountId);
    // 已經存的 Postback 資料可能不在目前的選單裡（選單改過），那就用手動輸入顯示
    const [manual, setManual] = useState(() => !!rule && rule.trigger === 'Postback' && !!rule.value);
    const useManual = manual || options.length === 0;
    const save = useSaveTagRule(accountId);

    const submit = (e: React.FormEvent) => {
        e.preventDefault();
        if (!tagId) {
            toast.warning('請選擇要貼的標籤');
            return;
        }
        if (trigger !== 'Follow' && !value.trim()) {
            toast.warning(trigger === 'Keyword' ? '請輸入關鍵字' : '請選擇圖文選單的區塊');
            return;
        }
        const input: SaveTagRuleInput = {
            tagId,
            trigger,
            value: trigger === 'Follow' ? null : value.trim(),
            match,
            enabled: rule?.enabled ?? true,
        };
        save.mutate(
            { id: rule?.id, input },
            {
                onSuccess: () => {
                    toast.success(rule ? '已更新規則' : '已新增規則');
                    onClose();
                },
            },
        );
    };

    return (
        <Dialog open onOpenChange={(o) => !o && onClose()}>
            <DialogContent className="max-w-lg">
                <DialogHeader>
                    <DialogTitle>{rule ? '編輯規則' : '新增自動貼標規則'}</DialogTitle>
                </DialogHeader>
                <form onSubmit={submit} className="space-y-4">
                    <div className="space-y-1.5">
                        <Label>當好友…</Label>
                        <Select
                            value={trigger}
                            onValueChange={(v) => {
                                setTrigger(v as AutoTagTrigger);
                                setValue('');
                            }}
                        >
                            <SelectTrigger className="w-full" aria-label="觸發條件">
                                <SelectValue />
                            </SelectTrigger>
                            <SelectContent>
                                {(Object.keys(TRIGGER_TEXT) as AutoTagTrigger[]).map((t) => (
                                    <SelectItem key={t} value={t}>
                                        {TRIGGER_TEXT[t]}
                                    </SelectItem>
                                ))}
                            </SelectContent>
                        </Select>
                        {trigger === 'Follow' && <p className="text-xs text-muted-foreground">包含封鎖後又解除封鎖的人。LINE 不會告訴我們好友是從哪個管道加入的。</p>}
                    </div>

                    {trigger === 'Keyword' && (
                        <div className="grid gap-3 sm:grid-cols-[1fr_9rem]">
                            <div className="space-y-1.5">
                                <Label htmlFor="rule-keyword">關鍵字</Label>
                                <Input id="rule-keyword" value={value} onChange={(e) => setValue(e.target.value)} maxLength={100} placeholder="例如：訂位" />
                            </div>
                            <div className="space-y-1.5">
                                <Label>比對方式</Label>
                                <Select value={match} onValueChange={(v) => setMatch(v as KeywordMatch)}>
                                    <SelectTrigger className="w-full" aria-label="比對方式">
                                        <SelectValue />
                                    </SelectTrigger>
                                    <SelectContent>
                                        <SelectItem value="Exact">完全一樣</SelectItem>
                                        <SelectItem value="Contains">訊息裡有</SelectItem>
                                    </SelectContent>
                                </Select>
                            </div>
                            <p className="text-xs text-muted-foreground sm:col-span-2">不分大小寫、會忽略前後空白。「訊息裡有」：好友傳「我想訂位」也算。</p>
                        </div>
                    )}

                    {trigger === 'Postback' && (
                        <div className="space-y-1.5">
                            <Label htmlFor="rule-postback">圖文選單的區塊</Label>
                            {useManual ? (
                                <Input id="rule-postback" value={value} onChange={(e) => setValue(e.target.value)} maxLength={300} placeholder="區塊的 Postback 資料" />
                            ) : (
                                <Select value={value} onValueChange={setValue}>
                                    <SelectTrigger id="rule-postback" className="w-full" aria-label="圖文選單的區塊">
                                        <SelectValue placeholder="選擇區塊" />
                                    </SelectTrigger>
                                    <SelectContent>
                                        {options.map((o) => (
                                            <SelectItem key={`${o.menuName}-${o.areaNumber}-${o.data}`} value={o.data}>
                                                {o.menuName}・第 {o.areaNumber} 格（{o.data}）
                                            </SelectItem>
                                        ))}
                                    </SelectContent>
                                </Select>
                            )}
                            <p className="text-xs text-muted-foreground">
                                {options.length === 0
                                    ? '目前的圖文選單沒有設成「Postback」的區塊：到圖文選單把某一格的動作改成 Postback，就能在這裡選。'
                                    : '只有動作設成「Postback」的區塊會出現在這裡。'}
                                {options.length > 0 && (
                                    <button type="button" className="ml-1 underline underline-offset-2" onClick={() => setManual((m) => !m)}>
                                        {useManual ? '從清單選' : '自己輸入'}
                                    </button>
                                )}
                            </p>
                        </div>
                    )}

                    <div className="space-y-1.5">
                        <Label>就貼上標籤</Label>
                        <Select value={tagId} onValueChange={setTagId}>
                            <SelectTrigger className="w-full" aria-label="要貼的標籤">
                                <SelectValue placeholder="選擇標籤" />
                            </SelectTrigger>
                            <SelectContent>
                                {tags.map((t) => (
                                    <SelectItem key={t.id} value={t.id}>
                                        <TagChip tag={t} />
                                    </SelectItem>
                                ))}
                            </SelectContent>
                        </Select>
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
