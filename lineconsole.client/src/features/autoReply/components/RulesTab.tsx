import { ArrowDown, ArrowUp, Loader2, Pencil, Plus, Trash2, X } from 'lucide-react';
import { useState } from 'react';
import { toast } from 'sonner';

import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Dialog, DialogContent, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/components/ui/select';
import { Switch } from '@/components/ui/switch';
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table';
import { type MessageItem, newMessage } from '@/features/broadcasts/api/broadcastsAPI';
import LinePreview from '@/features/broadcasts/components/LinePreview';
import { formatDateTime, formatNumber } from '@/features/friends/utils/format';
import { type KeywordMatch, type Tag, useTags } from '@/features/tags/api/tagsAPI';
import ConfirmDialog from '@/features/tags/components/ConfirmDialog';
import { TagChip, TagPicker } from '@/features/tags/components/TagChip';

import { AUTO_REPLY_LIMITS, type AutoReplyRule, type SaveRuleInput, useAutoReplyActions, useAutoReplyRules } from '../api/autoReplyAPI';
import MessageList from './MessageList';

const MATCH_TEXT: Record<KeywordMatch, string> = { Exact: '整句完全一樣', Contains: '句子裡有這個字' };

const toInput = (r: AutoReplyRule): SaveRuleInput => ({
    name: r.name,
    keywords: r.keywords,
    match: r.match,
    messages: r.messages,
    tagIds: r.tags.map((t) => t.id),
    enabled: r.enabled,
});

/** 關鍵字回覆：客人傳的話符合關鍵字就回固定內容（由上到下比對，第一條符合的才回） */
export default function RulesTab({ accountId, accountName }: { accountId: string; accountName: string }) {
    const { data: rules = [], isLoading } = useAutoReplyRules(accountId);
    const { data: tags = [] } = useTags(accountId);
    const { saveRule, deleteRule, reorder } = useAutoReplyActions(accountId);
    const [editing, setEditing] = useState<AutoReplyRule | 'new' | null>(null);
    const [deleting, setDeleting] = useState<AutoReplyRule | null>(null);

    const move = (i: number, d: -1 | 1) => {
        const ids = rules.map((r) => r.id);
        [ids[i], ids[i + d]] = [ids[i + d], ids[i]];
        reorder.mutate(ids);
    };

    return (
        <Card>
            <CardHeader className="flex flex-row items-start justify-between gap-4">
                <div className="space-y-1.5">
                    <CardTitle className="text-base">關鍵字回覆</CardTitle>
                    <CardDescription>
                        客人傳的話符合關鍵字，就馬上回固定的內容，也可以順便貼標籤。由上到下比對，只回第一條符合的；全形半形、大小寫都當成一樣。
                    </CardDescription>
                </div>
                <Button size="sm" onClick={() => setEditing('new')} disabled={rules.length >= AUTO_REPLY_LIMITS.rules}>
                    <Plus className="h-4 w-4" />
                    新增規則
                </Button>
            </CardHeader>
            <CardContent>
                {isLoading ? (
                    <p className="text-sm text-muted-foreground">載入中...</p>
                ) : rules.length === 0 ? (
                    <p className="py-8 text-center text-sm text-muted-foreground">
                        還沒有規則。常見的有「營業時間」、「菜單」、「地址」、「怎麼訂位」。圖文選單的按鈕如果是「替好友傳一句話」，也可以用這裡回覆。
                    </p>
                ) : (
                    <Table>
                        <TableHeader>
                            <TableRow>
                                <TableHead className="w-20">順序</TableHead>
                                <TableHead>規則</TableHead>
                                <TableHead className="text-right">回覆次數</TableHead>
                                <TableHead className="w-16">啟用</TableHead>
                                <TableHead className="w-24" />
                            </TableRow>
                        </TableHeader>
                        <TableBody>
                            {rules.map((r, i) => (
                                <TableRow key={r.id} className={r.enabled ? '' : 'opacity-60'}>
                                    <TableCell>
                                        <div className="flex">
                                            <Button
                                                variant="ghost"
                                                size="icon"
                                                className="h-7 w-7"
                                                aria-label={`「${r.name}」往上移`}
                                                disabled={i === 0 || reorder.isPending}
                                                onClick={() => move(i, -1)}
                                            >
                                                <ArrowUp className="h-4 w-4" />
                                            </Button>
                                            <Button
                                                variant="ghost"
                                                size="icon"
                                                className="h-7 w-7"
                                                aria-label={`「${r.name}」往下移`}
                                                disabled={i === rules.length - 1 || reorder.isPending}
                                                onClick={() => move(i, 1)}
                                            >
                                                <ArrowDown className="h-4 w-4" />
                                            </Button>
                                        </div>
                                    </TableCell>
                                    <TableCell>
                                        <p className="font-medium">{r.name}</p>
                                        <p className="text-xs text-muted-foreground mt-0.5">
                                            {MATCH_TEXT[r.match]}：{r.keywords.map((k) => `「${k}」`).join('、')}
                                        </p>
                                        {r.tags.length > 0 && (
                                            <div className="mt-1 flex flex-wrap items-center gap-1">
                                                <span className="text-xs text-muted-foreground">貼標籤</span>
                                                {r.tags.map((t) => (
                                                    <TagChip key={t.id} tag={t} />
                                                ))}
                                            </div>
                                        )}
                                    </TableCell>
                                    <TableCell className="text-right tabular-nums">
                                        {formatNumber(r.hitCount)}
                                        {r.lastHitAt && <p className="text-xs text-muted-foreground">最近 {formatDateTime(r.lastHitAt)}</p>}
                                    </TableCell>
                                    <TableCell>
                                        <Switch
                                            checked={r.enabled}
                                            aria-label={`啟用「${r.name}」`}
                                            disabled={saveRule.isPending}
                                            onCheckedChange={(enabled) => saveRule.mutate({ id: r.id, input: { ...toInput(r), enabled } })}
                                        />
                                    </TableCell>
                                    <TableCell>
                                        <div className="flex justify-end gap-1">
                                            <Button variant="ghost" size="icon" aria-label={`編輯「${r.name}」`} onClick={() => setEditing(r)}>
                                                <Pencil className="h-4 w-4" />
                                            </Button>
                                            <Button variant="ghost" size="icon" aria-label={`刪除「${r.name}」`} onClick={() => setDeleting(r)}>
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

            {editing && (
                <RuleDialog
                    accountId={accountId}
                    accountName={accountName}
                    tags={tags}
                    rule={editing === 'new' ? null : editing}
                    onClose={() => setEditing(null)}
                />
            )}

            <ConfirmDialog
                open={!!deleting}
                title={`刪除規則「${deleting?.name}」？`}
                pending={deleteRule.isPending}
                onCancel={() => setDeleting(null)}
                onConfirm={() =>
                    deleting &&
                    deleteRule.mutate(deleting.id, {
                        onSuccess: () => {
                            toast.success('已刪除規則');
                            setDeleting(null);
                        },
                    })
                }
            >
                <p>客人再傳這些關鍵字就不會自動回覆了（已經回過的紀錄會留著）。</p>
            </ConfirmDialog>
        </Card>
    );
}

interface RuleDialogProps {
    accountId: string;
    accountName: string;
    tags: Tag[];
    rule: AutoReplyRule | null;
    onClose: () => void;
}

function RuleDialog({ accountId, accountName, tags, rule, onClose }: RuleDialogProps) {
    const [name, setName] = useState(rule?.name ?? '');
    const [keywords, setKeywords] = useState<string[]>(rule?.keywords ?? []);
    const [draft, setDraft] = useState('');
    const [match, setMatch] = useState<KeywordMatch>(rule?.match ?? 'Contains');
    const [messages, setMessages] = useState<MessageItem[]>(rule?.messages ?? [newMessage('text')]);
    const [tagIds, setTagIds] = useState<string[]>(rule?.tags.map((t) => t.id) ?? []);
    const { saveRule } = useAutoReplyActions(accountId);

    /** 輸入框裡還沒按 Enter 的字也算進去 */
    const allKeywords = () => {
        const extra = draft.split(/[,，、\n]/).map((k) => k.trim()).filter(Boolean);
        return [...new Set([...keywords, ...extra])];
    };
    const addDraft = () => {
        setKeywords(allKeywords().slice(0, AUTO_REPLY_LIMITS.keywords));
        setDraft('');
    };

    const submit = (e: React.FormEvent) => {
        e.preventDefault();
        const list = allKeywords();
        if (list.length === 0) {
            toast.warning('請至少輸入一個關鍵字');
            return;
        }
        if (tagIds.length > AUTO_REPLY_LIMITS.tagsPerRule) {
            toast.warning(`一條規則最多貼 ${AUTO_REPLY_LIMITS.tagsPerRule} 個標籤`);
            return;
        }
        saveRule.mutate(
            { id: rule?.id, input: { name: name.trim(), keywords: list, match, messages, tagIds, enabled: rule?.enabled ?? true } },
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
            <DialogContent className="max-w-4xl max-h-[90vh] overflow-y-auto">
                <DialogHeader>
                    <DialogTitle>{rule ? '編輯關鍵字回覆' : '新增關鍵字回覆'}</DialogTitle>
                </DialogHeader>
                <form onSubmit={submit} className="grid gap-6 md:grid-cols-[1fr_280px]">
                    <div className="space-y-4">
                        <div className="space-y-1.5">
                            <Label htmlFor="rule-keywords">關鍵字（最多 {AUTO_REPLY_LIMITS.keywords} 個）</Label>
                            <Input
                                id="rule-keywords"
                                value={draft}
                                maxLength={AUTO_REPLY_LIMITS.keyword * 2}
                                placeholder="輸入後按 Enter，例如：營業時間"
                                onChange={(e) => setDraft(e.target.value)}
                                onKeyDown={(e) => {
                                    if (e.key === 'Enter' && !e.nativeEvent.isComposing) {
                                        e.preventDefault();
                                        addDraft();
                                    }
                                }}
                                onBlur={() => draft.trim() && addDraft()}
                                autoFocus
                            />
                            {keywords.length > 0 && (
                                <div className="flex flex-wrap gap-1">
                                    {keywords.map((k) => (
                                        <span key={k} className="inline-flex items-center gap-1 rounded-full border bg-muted px-2 py-0.5 text-xs">
                                            {k}
                                            <button
                                                type="button"
                                                className="-mr-1 rounded-full p-0.5 hover:bg-black/10"
                                                aria-label={`移除關鍵字「${k}」`}
                                                onClick={() => setKeywords(keywords.filter((x) => x !== k))}
                                            >
                                                <X className="h-3 w-3" />
                                            </button>
                                        </span>
                                    ))}
                                </div>
                            )}
                        </div>

                        <div className="grid gap-4 sm:grid-cols-2">
                            <div className="space-y-1.5">
                                <Label htmlFor="rule-match">怎樣算符合</Label>
                                <Select value={match} onValueChange={(v) => setMatch(v as KeywordMatch)}>
                                    <SelectTrigger id="rule-match">
                                        <SelectValue />
                                    </SelectTrigger>
                                    <SelectContent>
                                        <SelectItem value="Contains">句子裡有這個字就算</SelectItem>
                                        <SelectItem value="Exact">整句完全一樣才算</SelectItem>
                                    </SelectContent>
                                </Select>
                                <p className="text-xs text-muted-foreground">
                                    {match === 'Contains' ? '例如關鍵字「營業」，客人問「今天有營業嗎」也會回。' : '適合圖文選單的按鈕（按下去會傳固定的字）。'}
                                </p>
                            </div>
                            <div className="space-y-1.5">
                                <Label htmlFor="rule-name">規則名稱（可以不填）</Label>
                                <Input
                                    id="rule-name"
                                    value={name}
                                    maxLength={AUTO_REPLY_LIMITS.name}
                                    placeholder={keywords[0] ?? '不填就用第一個關鍵字'}
                                    onChange={(e) => setName(e.target.value)}
                                />
                            </div>
                        </div>

                        <div className="space-y-1.5">
                            <Label htmlFor="rule-tags">符合時也貼上標籤（可以不選）</Label>
                            <TagPicker id="rule-tags" tags={tags} value={tagIds} onChange={setTagIds} placeholder="不貼標籤" />
                        </div>

                        <div className="space-y-1.5">
                            <Label>回覆內容</Label>
                            <MessageList accountId={accountId} value={messages} onChange={setMessages} />
                        </div>

                        <div className="flex justify-end gap-2">
                            <Button type="button" variant="outline" onClick={onClose}>
                                取消
                            </Button>
                            <Button type="submit" disabled={saveRule.isPending}>
                                {saveRule.isPending && <Loader2 className="h-4 w-4 animate-spin" />}
                                儲存
                            </Button>
                        </div>
                    </div>
                    <div className="space-y-2">
                        <p className="text-sm font-medium">預覽</p>
                        <LinePreview accountName={accountName} messages={messages} />
                    </div>
                </form>
            </DialogContent>
        </Dialog>
    );
}
