import { ChevronLeft, ChevronRight, Download, Search, Tag as TagIcon, Upload, X } from 'lucide-react';
import { useEffect, useRef, useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';

import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/components/ui/select';
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table';
import { useCurrentAccount } from '@/features/accounts/stores/currentAccount';
import { tagsAPI, useTags } from '@/features/tags/api/tagsAPI';
import { TagChip } from '@/features/tags/components/TagChip';

import { type FriendQuery, useFriends } from '../api/friendsAPI';
import BulkTagDialog from '../components/BulkTagDialog';
import ImportTagsDialog from '../components/ImportTagsDialog';
import { formatDateTime, formatNumber } from '../utils/format';

const PAGE_SIZE = 20;
const MAX_CHIPS = 3;
/** 後端一次最多改 1,000 位好友的標籤 */
const MAX_BULK = 1000;
type StatusFilter = 'all' | 'following' | 'blocked';

/** 打字停 300ms 才查詢，不要每個字都打一次 API */
function useDebounced<T>(value: T, ms = 300) {
    const [debounced, setDebounced] = useState(value);
    useEffect(() => {
        const t = setTimeout(() => setDebounced(value), ms);
        return () => clearTimeout(t);
    }, [value, ms]);
    return debounced;
}

/** 可以是「部分選取」的勾選框（全選用） */
function Checkbox({ checked, indeterminate = false, onChange, label }: { checked: boolean; indeterminate?: boolean; onChange: (v: boolean) => void; label: string }) {
    const ref = useRef<HTMLInputElement>(null);
    useEffect(() => {
        if (ref.current) ref.current.indeterminate = indeterminate;
    }, [indeterminate]);
    return <input ref={ref} type="checkbox" className="h-4 w-4 cursor-pointer accent-primary" checked={checked} onChange={(e) => onChange(e.target.checked)} aria-label={label} />;
}

export default function FriendsPage() {
    const account = useCurrentAccount();
    const accountId = account?.id ?? '';
    const [searchParams, setSearchParams] = useSearchParams();
    const [keyword, setKeyword] = useState('');
    const [status, setStatus] = useState<StatusFilter>('all');
    const tagId = searchParams.get('tag') ?? '';
    const [page, setPage] = useState(1);
    const [selected, setSelected] = useState<Set<string>>(new Set());
    const [bulk, setBulk] = useState<'add' | 'remove' | null>(null);
    const [importing, setImporting] = useState(false);
    const debouncedKeyword = useDebounced(keyword.trim());
    const { data: tags = [] } = useTags(accountId);

    // 條件變了回到第一頁、清掉勾選
    useEffect(() => {
        setPage(1);
        setSelected(new Set());
    }, [debouncedKeyword, status, tagId, accountId]);

    const setTagFilter = (id: string) => {
        const next = new URLSearchParams(searchParams);
        if (id) next.set('tag', id);
        else next.delete('tag');
        setSearchParams(next, { replace: true });
    };

    const query: FriendQuery = {
        page,
        pageSize: PAGE_SIZE,
        ...(status !== 'all' && { status }),
        ...(debouncedKeyword && { keyword: debouncedKeyword }),
        ...(tagId && { tagId }),
    };
    const { data, isLoading, isError, isFetching } = useFriends(accountId, query);
    const totalPages = data ? Math.max(1, Math.ceil(data.total / data.pageSize)) : 1;
    const pageIds = data?.items.map((f) => f.id) ?? [];
    const pageSelected = pageIds.filter((id) => selected.has(id)).length;
    // 篩選的標籤被刪掉了就不要卡在空名單
    const tagMissing = !!tagId && tags.length > 0 && !tags.some((t) => t.id === tagId);

    const toggle = (id: string, on: boolean) =>
        setSelected((prev) => {
            const next = new Set(prev);
            if (on) next.add(id);
            else next.delete(id);
            return next;
        });
    const togglePage = (on: boolean) =>
        setSelected((prev) => {
            const next = new Set(prev);
            for (const id of pageIds) {
                if (on) next.add(id);
                else next.delete(id);
            }
            return next;
        });

    if (!account) {
        return (
            <div className="p-6 max-w-6xl mx-auto">
                <h1 className="text-2xl font-bold mb-6">好友管理</h1>
                <div className="text-center py-16 border rounded-lg bg-card space-y-4">
                    <p className="text-muted-foreground">還沒有綁定 LINE 官方帳號</p>
                    <Button asChild>
                        <Link to="/accounts">去綁定官方帳號</Link>
                    </Button>
                </div>
            </div>
        );
    }

    const filtered = !!debouncedKeyword || status !== 'all' || !!tagId;

    return (
        <div className="p-6 space-y-6 max-w-6xl mx-auto">
            <div className="flex flex-wrap items-start justify-between gap-4">
                <div>
                    <h1 className="text-2xl font-bold">好友管理</h1>
                    <p className="text-sm text-muted-foreground mt-1">
                        官方帳號：{account.channelName}・好友加入、封鎖、傳訊息時 LINE 會透過 Webhook 通知，名單自動更新
                    </p>
                </div>
                <div className="flex gap-2">
                    <Button variant="outline" size="sm" onClick={() => setImporting(true)}>
                        <Upload className="h-4 w-4" />
                        匯入標籤
                    </Button>
                    <Button variant="outline" size="sm" asChild>
                        <a href={tagsAPI.exportUrl(accountId)} download>
                            <Download className="h-4 w-4" />
                            匯出 CSV
                        </a>
                    </Button>
                </div>
            </div>

            {/* 篩選：一列，放在名單上方 */}
            <div className="flex flex-wrap items-center gap-3">
                <div className="relative w-full sm:w-64">
                    <Search className="absolute left-2.5 top-2.5 h-4 w-4 text-muted-foreground" />
                    <Input value={keyword} onChange={(e) => setKeyword(e.target.value)} placeholder="搜尋顯示名稱" className="pl-8" aria-label="搜尋顯示名稱" />
                </div>
                <Select value={status} onValueChange={(v) => setStatus(v as StatusFilter)}>
                    <SelectTrigger className="w-32" aria-label="好友狀態">
                        <SelectValue />
                    </SelectTrigger>
                    <SelectContent>
                        <SelectItem value="all">全部狀態</SelectItem>
                        <SelectItem value="following">追蹤中</SelectItem>
                        <SelectItem value="blocked">已封鎖</SelectItem>
                    </SelectContent>
                </Select>
                <Select value={tagMissing ? 'all' : tagId || 'all'} onValueChange={(v) => setTagFilter(v === 'all' ? '' : v)}>
                    <SelectTrigger className="w-44" aria-label="標籤">
                        <SelectValue />
                    </SelectTrigger>
                    <SelectContent>
                        <SelectItem value="all">全部標籤</SelectItem>
                        {tags.map((t) => (
                            <SelectItem key={t.id} value={t.id}>
                                <TagChip tag={t} />
                            </SelectItem>
                        ))}
                    </SelectContent>
                </Select>
                {data && <span className="text-sm text-muted-foreground">共 {formatNumber(data.total)} 位</span>}
            </div>

            {/* 勾選好友後出現：一次貼上或拿掉標籤 */}
            {selected.size > 0 && (
                <div className="flex flex-wrap items-center gap-2 rounded-lg border bg-muted/50 px-4 py-2 text-sm" role="region" aria-label="批次操作">
                    <span className="font-medium">已選 {formatNumber(selected.size)} 位</span>
                    {selected.size > MAX_BULK && <span className="text-red-600 dark:text-red-400">一次最多 {formatNumber(MAX_BULK)} 位</span>}
                    <Button
                        size="sm"
                        onClick={() => setBulk('add')}
                        disabled={tags.length === 0 || selected.size > MAX_BULK}
                        title={tags.length === 0 ? '先到「標籤」新增標籤' : undefined}
                    >
                        <TagIcon className="h-4 w-4" />
                        貼上標籤
                    </Button>
                    <Button size="sm" variant="outline" onClick={() => setBulk('remove')} disabled={tags.length === 0 || selected.size > MAX_BULK}>
                        拿掉標籤
                    </Button>
                    <Button size="sm" variant="ghost" onClick={() => setSelected(new Set())}>
                        <X className="h-4 w-4" />
                        取消選取
                    </Button>
                </div>
            )}

            {isLoading ? (
                <p>載入中...</p>
            ) : isError || !data ? (
                <p className="text-red-500">讀取好友名單失敗</p>
            ) : data.items.length === 0 ? (
                <div className="text-center py-16 border rounded-lg bg-card text-muted-foreground">
                    {filtered ? '沒有符合條件的好友' : '還沒有好友資料：設定好 Webhook 後，好友加入就會出現在這裡'}
                </div>
            ) : (
                <div className={`rounded-lg border bg-card transition-opacity ${isFetching ? 'opacity-70' : ''}`}>
                    <Table>
                        <TableHeader>
                            <TableRow>
                                <TableHead className="w-10">
                                    <Checkbox
                                        checked={pageSelected > 0 && pageSelected === pageIds.length}
                                        indeterminate={pageSelected > 0 && pageSelected < pageIds.length}
                                        onChange={togglePage}
                                        label="選取這一頁的好友"
                                    />
                                </TableHead>
                                <TableHead>好友</TableHead>
                                <TableHead>狀態</TableHead>
                                <TableHead>標籤</TableHead>
                                <TableHead>加入時間</TableHead>
                                <TableHead>最後傳訊息</TableHead>
                            </TableRow>
                        </TableHeader>
                        <TableBody>
                            {data.items.map((f) => (
                                <TableRow key={f.id} data-state={selected.has(f.id) ? 'selected' : undefined}>
                                    <TableCell>
                                        <Checkbox checked={selected.has(f.id)} onChange={(on) => toggle(f.id, on)} label={`選取 ${f.displayName ?? f.lineUserId}`} />
                                    </TableCell>
                                    <TableCell>
                                        <div className="flex items-center gap-3">
                                            <div className="flex h-8 w-8 shrink-0 items-center justify-center rounded-full bg-muted text-sm font-medium">
                                                {(f.displayName ?? '?').slice(0, 1)}
                                            </div>
                                            <div className="min-w-0">
                                                <div className="font-medium">{f.displayName ?? '（未取得名稱）'}</div>
                                                <div className="truncate font-mono text-xs text-muted-foreground">{f.lineUserId}</div>
                                            </div>
                                        </div>
                                    </TableCell>
                                    <TableCell>
                                        {f.status === 'Following' ? (
                                            <Badge variant="secondary">追蹤中</Badge>
                                        ) : (
                                            <Badge variant="outline" title={`封鎖時間：${formatDateTime(f.blockedAt)}`}>
                                                已封鎖
                                            </Badge>
                                        )}
                                    </TableCell>
                                    <TableCell className="whitespace-normal">
                                        <div className="flex max-w-64 flex-wrap gap-1">
                                            {f.tags.slice(0, MAX_CHIPS).map((t) => (
                                                <TagChip key={t.id} tag={t} />
                                            ))}
                                            {f.tags.length > MAX_CHIPS && (
                                                <span className="text-xs text-muted-foreground" title={f.tags.slice(MAX_CHIPS).map((t) => t.name).join('、')}>
                                                    +{f.tags.length - MAX_CHIPS}
                                                </span>
                                            )}
                                        </div>
                                    </TableCell>
                                    <TableCell className="tabular-nums">{formatDateTime(f.followedAt)}</TableCell>
                                    <TableCell className="tabular-nums">{formatDateTime(f.lastMessageAt)}</TableCell>
                                </TableRow>
                            ))}
                        </TableBody>
                    </Table>
                    <div className="flex items-center justify-between border-t px-4 py-3 text-sm">
                        <span className="text-muted-foreground">
                            第 {data.page} / {totalPages} 頁
                        </span>
                        <div className="flex gap-2">
                            <Button variant="outline" size="sm" disabled={page <= 1} onClick={() => setPage((p) => p - 1)}>
                                <ChevronLeft className="h-4 w-4" />
                                上一頁
                            </Button>
                            <Button variant="outline" size="sm" disabled={page >= totalPages} onClick={() => setPage((p) => p + 1)}>
                                下一頁
                                <ChevronRight className="h-4 w-4" />
                            </Button>
                        </div>
                    </div>
                </div>
            )}

            {bulk && (
                <BulkTagDialog
                    accountId={accountId}
                    mode={bulk}
                    friendIds={[...selected]}
                    tags={tags}
                    onClose={() => setBulk(null)}
                    onDone={() => {
                        setBulk(null);
                        setSelected(new Set());
                    }}
                />
            )}
            {importing && <ImportTagsDialog accountId={accountId} onClose={() => setImporting(false)} />}
        </div>
    );
}
