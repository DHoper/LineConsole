import { Alert, Avatar, Button, Card, Checkbox, Empty, Flex, Input, Select, Skeleton, Tag, Typography } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import { ChevronLeft, ChevronRight, Download, Search, Tag as TagIcon, Upload, X } from 'lucide-react';
import { useEffect, useState } from 'react';
import { useNavigate, useSearchParams } from 'react-router-dom';

import Page from '@/components/Page';
import ResponsiveTable from '@/components/ResponsiveTable';
import { useCurrentAccount } from '@/features/accounts/stores/currentAccount';
import { tagsAPI, useTags } from '@/features/tags/api/tagsAPI';
import { TagChip } from '@/features/tags/components/TagChip';

import { type Friend, type FriendQuery, useFriends } from '../api/friendsAPI';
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

function FriendName({ f }: { f: Friend }) {
    return (
        <div className="flex min-w-0 items-center gap-3">
            <Avatar className="shrink-0">{(f.displayName ?? '?').slice(0, 1)}</Avatar>
            <div className="min-w-0">
                <div className="truncate font-medium">{f.displayName ?? '（未取得名稱）'}</div>
                <div className="truncate font-mono text-xs text-muted-foreground">{f.lineUserId}</div>
            </div>
        </div>
    );
}

function FriendStatusTag({ f }: { f: Friend }) {
    return f.status === 'Following' ? (
        <Tag color="green">追蹤中</Tag>
    ) : (
        <Tag title={`封鎖時間：${formatDateTime(f.blockedAt)}`}>已封鎖</Tag>
    );
}

function FriendTags({ f }: { f: Friend }) {
    if (f.tags.length === 0) return <span className="text-xs text-muted-foreground">—</span>;
    return (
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
    );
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
    const navigate = useNavigate();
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
            <Page title="好友管理" description="看誰加了好友、誰封鎖了，替好友貼標籤分類">
                <Card>
                    <Empty description="還沒有綁定 LINE 官方帳號，綁好之後好友名單就會出現在這裡">
                        <Button type="primary" onClick={() => navigate('/accounts')}>
                            去綁定官方帳號
                        </Button>
                    </Empty>
                </Card>
            </Page>
        );
    }

    const filtered = !!debouncedKeyword || status !== 'all' || !!tagId;
    const allOnPage = pageSelected > 0 && pageSelected === pageIds.length;
    const someOnPage = pageSelected > 0 && pageSelected < pageIds.length;

    const pageCheckbox = (
        <Checkbox checked={allOnPage} indeterminate={someOnPage} onChange={(e) => togglePage(e.target.checked)} aria-label="選取這一頁的好友" />
    );
    const rowCheckbox = (f: Friend) => (
        <Checkbox checked={selected.has(f.id)} onChange={(e) => toggle(f.id, e.target.checked)} aria-label={`選取 ${f.displayName ?? f.lineUserId}`} />
    );

    const columns: ColumnsType<Friend> = [
        { key: 'select', title: pageCheckbox, width: 48, render: (_, f) => rowCheckbox(f) },
        { key: 'friend', title: '好友', render: (_, f) => <FriendName f={f} /> },
        { key: 'status', title: '狀態', render: (_, f) => <FriendStatusTag f={f} /> },
        { key: 'tags', title: '標籤', render: (_, f) => <FriendTags f={f} /> },
        { key: 'followedAt', title: '加入時間', render: (_, f) => <span className="whitespace-nowrap tabular-nums">{formatDateTime(f.followedAt)}</span> },
        { key: 'lastMessageAt', title: '最後傳訊息', render: (_, f) => <span className="whitespace-nowrap tabular-nums">{formatDateTime(f.lastMessageAt)}</span> },
    ];

    const clearFilters = () => {
        setKeyword('');
        setStatus('all');
        setTagFilter('');
    };

    return (
        <Page
            title="好友管理"
            description={`官方帳號：${account.channelName}・好友加入、封鎖、傳訊息時 LINE 會透過 Webhook 通知，名單自動更新`}
            width="wide"
            extra={
                <>
                    <Button icon={<Upload size={16} />} onClick={() => setImporting(true)}>
                        匯入標籤
                    </Button>
                    <Button icon={<Download size={16} />} href={tagsAPI.exportUrl(accountId)} download>
                        匯出 CSV
                    </Button>
                </>
            }
        >
            <Card styles={{ body: { padding: 0 } }}>
                {/* 篩選：一列，放在名單上方 */}
                <div className="flex flex-col gap-3 border-b border-border p-4 sm:flex-row sm:flex-wrap sm:items-center">
                    <Input
                        allowClear
                        value={keyword}
                        onChange={(e) => setKeyword(e.target.value)}
                        placeholder="搜尋顯示名稱"
                        aria-label="搜尋顯示名稱"
                        prefix={<Search size={16} className="text-muted-foreground" />}
                        className="w-full sm:!w-64"
                    />
                    <div className="grid grid-cols-2 gap-3 sm:flex">
                        <Select<StatusFilter>
                            value={status}
                            onChange={setStatus}
                            aria-label="好友狀態"
                            className="w-full sm:!w-32"
                            options={[
                                { value: 'all', label: '全部狀態' },
                                { value: 'following', label: '追蹤中' },
                                { value: 'blocked', label: '已封鎖' },
                            ]}
                        />
                        <Select<string>
                            value={tagMissing ? 'all' : tagId || 'all'}
                            onChange={(v) => setTagFilter(v === 'all' ? '' : v)}
                            aria-label="標籤"
                            className="w-full sm:!w-44"
                            options={[{ value: 'all', label: '全部標籤' }, ...tags.map((t) => ({ value: t.id, label: <TagChip tag={t} /> }))]}
                        />
                    </div>
                    {data && (
                        <Typography.Text type="secondary" className="text-sm sm:ml-auto">
                            共 {formatNumber(data.total)} 位
                        </Typography.Text>
                    )}
                </div>

                {/* 勾選好友後出現：一次貼上或拿掉標籤（手機上固定在畫面最下面，捲到哪裡都按得到） */}
                {selected.size > 0 && (
                    <div
                        className="fixed inset-x-3 bottom-3 z-20 flex flex-wrap items-center gap-2 rounded-lg border border-[#b7e4c7] bg-[#f0faf3] px-4 py-2 text-sm shadow-lg md:static md:z-auto md:rounded-none md:border-0 md:border-b md:border-border md:shadow-none"
                        role="region"
                        aria-label="批次操作"
                    >
                        <span className="font-medium">已選 {formatNumber(selected.size)} 位</span>
                        {selected.size > MAX_BULK && <span className="text-red-600 dark:text-red-400">一次最多 {formatNumber(MAX_BULK)} 位</span>}
                        <Flex wrap gap={8} className="ml-auto">
                            <Button size="small" type="text" icon={<X size={16} />} onClick={() => setSelected(new Set())}>
                                取消選取
                            </Button>
                            <Button size="small" onClick={() => setBulk('remove')} disabled={tags.length === 0 || selected.size > MAX_BULK}>
                                拿掉標籤
                            </Button>
                            <Button
                                size="small"
                                type="primary"
                                icon={<TagIcon size={16} />}
                                onClick={() => setBulk('add')}
                                disabled={tags.length === 0 || selected.size > MAX_BULK}
                                title={tags.length === 0 ? '先到「標籤」新增標籤' : undefined}
                            >
                                貼上標籤
                            </Button>
                        </Flex>
                    </div>
                )}

                <div className="p-4">
                    {isLoading ? (
                        <Skeleton active avatar paragraph={{ rows: 6 }} />
                    ) : isError || !data ? (
                        <Alert type="error" showIcon title="讀取好友名單失敗" description="請重新整理頁面再試一次。" />
                    ) : data.items.length === 0 ? (
                        <Empty
                            className="py-8"
                            description={filtered ? '沒有符合條件的好友' : '還沒有好友資料：設定好 Webhook 後，好友加入就會出現在這裡'}
                        >
                            {filtered ? (
                                <Button onClick={clearFilters}>清除篩選條件</Button>
                            ) : (
                                <Button onClick={() => navigate('/accounts')}>查看 Webhook 設定</Button>
                            )}
                        </Empty>
                    ) : (
                        <div className={`space-y-3 transition-opacity ${isFetching ? 'opacity-70' : ''}`}>
                            {/* 手機上沒有表頭，選取整頁的勾選框放在清單上面 */}
                            <div className="md:hidden">
                                <Checkbox checked={allOnPage} indeterminate={someOnPage} onChange={(e) => togglePage(e.target.checked)} aria-label="選取這一頁的好友">
                                    <span className="text-muted-foreground">選取這一頁</span>
                                </Checkbox>
                            </div>
                            <ResponsiveTable<Friend>
                                rowKey="id"
                                columns={columns}
                                dataSource={data.items}
                                pagination={false}
                                rowClassName={(f) => (selected.has(f.id) ? 'ant-table-row-selected' : '')}
                                mobileCard={(f) => (
                                    <Card size="small" className={selected.has(f.id) ? '!border-[#05A046] !bg-[#f0faf3]' : ''}>
                                        <div className="flex items-start gap-3">
                                            <div className="pt-1.5">{rowCheckbox(f)}</div>
                                            <div className="min-w-0 flex-1 space-y-2">
                                                <div className="flex items-start justify-between gap-2">
                                                    <FriendName f={f} />
                                                    <FriendStatusTag f={f} />
                                                </div>
                                                {f.tags.length > 0 && <FriendTags f={f} />}
                                                <div className="grid grid-cols-2 gap-2 text-xs">
                                                    <div>
                                                        <div className="text-muted-foreground">加入時間</div>
                                                        <div className="tabular-nums">{formatDateTime(f.followedAt)}</div>
                                                    </div>
                                                    <div>
                                                        <div className="text-muted-foreground">最後傳訊息</div>
                                                        <div className="tabular-nums">{formatDateTime(f.lastMessageAt)}</div>
                                                    </div>
                                                </div>
                                            </div>
                                        </div>
                                    </Card>
                                )}
                            />
                            <div className="flex flex-wrap items-center justify-between gap-2 pt-1 text-sm">
                                <span className="text-muted-foreground">
                                    第 {data.page} / {totalPages} 頁
                                </span>
                                <Flex gap={8}>
                                    <Button disabled={page <= 1} icon={<ChevronLeft size={16} />} onClick={() => setPage((p) => p - 1)}>
                                        上一頁
                                    </Button>
                                    <Button disabled={page >= totalPages} icon={<ChevronRight size={16} />} iconPlacement="end" onClick={() => setPage((p) => p + 1)}>
                                        下一頁
                                    </Button>
                                </Flex>
                            </div>
                        </div>
                    )}
                </div>
            </Card>

            {/* 手機上批次操作列蓋在最下面，留空間不要擋到最後一位好友和換頁按鈕 */}
            {selected.size > 0 && <div className="h-28 md:hidden" aria-hidden />}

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
        </Page>
    );
}
