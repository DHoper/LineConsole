import { Loader2, Plus } from 'lucide-react';
import { useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';

import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table';
import { useCurrentAccount } from '@/features/accounts/stores/currentAccount';
import { formatDateTime, formatNumber } from '@/features/friends/utils/format';
import NoAccount from '@/features/tags/components/NoAccount';

import { type Broadcast, newMessage, useBroadcastActions, useBroadcasts, useMessageQuota } from '../api/broadcastsAPI';
import BroadcastStatusBadge from '../components/BroadcastStatusBadge';
import { audienceText } from '../components/broadcastText';

const PAGE_SIZE = 20;

/** 推播列表：本月剩餘則數、每一則的狀態、對象、送出人數、點擊 */
export default function BroadcastsPage() {
    const account = useCurrentAccount();
    const accountId = account?.id ?? '';
    const [page, setPage] = useState(1);
    const { data, isLoading } = useBroadcasts(accountId, page);
    const { save } = useBroadcastActions(accountId);
    const navigate = useNavigate();

    if (!account) return <NoAccount title="推播訊息" />;

    // 「新增」直接建一則空白草稿再打開編輯：之後的儲存、測試、發送都對同一則操作
    const create = () =>
        save.mutate(
            { input: { name: '', audience: 'All', segmentId: null, messages: [newMessage('text')], trackClicks: true, clickTagId: null } },
            { onSuccess: (res) => res.data && navigate(`/broadcasts/${res.data.id}`) },
        );

    const items = data?.items ?? [];
    const totalPages = data ? Math.max(1, Math.ceil(data.total / PAGE_SIZE)) : 1;

    return (
        <div className="p-6 space-y-6 max-w-5xl mx-auto">
            <div className="flex items-start justify-between gap-4">
                <div>
                    <h1 className="text-2xl font-bold">推播訊息</h1>
                    <p className="text-sm text-muted-foreground mt-1">發訊息給全部好友或某個分眾，可以立即發送或預約時間。網址會自動換成追蹤連結，看得到有多少人點。</p>
                </div>
                <Button onClick={create} disabled={save.isPending}>
                    {save.isPending ? <Loader2 className="h-4 w-4 animate-spin" /> : <Plus className="h-4 w-4" />}
                    新增推播
                </Button>
            </div>

            <QuotaCard accountId={accountId} />

            <Card>
                <CardHeader>
                    <CardTitle className="text-base">所有推播</CardTitle>
                </CardHeader>
                <CardContent>
                    {isLoading ? (
                        <p className="text-sm text-muted-foreground">載入中...</p>
                    ) : items.length === 0 ? (
                        <p className="py-8 text-center text-sm text-muted-foreground">還沒有推播。按右上角「新增推播」開始寫第一則。</p>
                    ) : (
                        <>
                            <Table>
                                <TableHeader>
                                    <TableRow>
                                        <TableHead>名稱</TableHead>
                                        <TableHead>狀態</TableHead>
                                        <TableHead>對象</TableHead>
                                        <TableHead>時間</TableHead>
                                        <TableHead className="text-right">送出</TableHead>
                                        <TableHead className="text-right">點擊</TableHead>
                                    </TableRow>
                                </TableHeader>
                                <TableBody>
                                    {items.map((b) => (
                                        <TableRow key={b.id} className="cursor-pointer" onClick={() => navigate(`/broadcasts/${b.id}`)}>
                                            <TableCell className="font-medium max-w-64 truncate">
                                                <Link to={`/broadcasts/${b.id}`} onClick={(e) => e.stopPropagation()} className="hover:underline">
                                                    {b.name}
                                                </Link>
                                            </TableCell>
                                            <TableCell>
                                                <BroadcastStatusBadge broadcast={b} />
                                            </TableCell>
                                            <TableCell className="text-sm text-muted-foreground max-w-48 truncate">{audienceText(b)}</TableCell>
                                            <TableCell className="text-sm text-muted-foreground whitespace-nowrap">{timeText(b)}</TableCell>
                                            <TableCell className="text-right tabular-nums">{started(b) ? formatNumber(b.sentCount) : '—'}</TableCell>
                                            <TableCell className="text-right tabular-nums">{b.trackClicks && started(b) ? formatNumber(b.clicks) : '—'}</TableCell>
                                        </TableRow>
                                    ))}
                                </TableBody>
                            </Table>
                            {totalPages > 1 && (
                                <div className="flex items-center justify-end gap-2 pt-4 text-sm">
                                    <Button variant="outline" size="sm" disabled={page <= 1} onClick={() => setPage(page - 1)}>
                                        上一頁
                                    </Button>
                                    <span className="tabular-nums text-muted-foreground">
                                        {page} / {totalPages}
                                    </span>
                                    <Button variant="outline" size="sm" disabled={page >= totalPages} onClick={() => setPage(page + 1)}>
                                        下一頁
                                    </Button>
                                </div>
                            )}
                        </>
                    )}
                </CardContent>
            </Card>
        </div>
    );
}

/** 開始發送之後才有送出人數、點擊 */
const started = (b: Broadcast) => b.status !== 'Draft' && b.status !== 'Scheduled';

function timeText(b: Broadcast) {
    switch (b.status) {
    case 'Draft':
        return `${formatDateTime(b.updatedAt)} 編輯`;
    case 'Scheduled':
        return `${formatDateTime(b.scheduledAt)} 預約`;
    default:
        return `${formatDateTime(b.startedAt ?? b.scheduledAt)} 發送`;
    }
}

function QuotaCard({ accountId }: { accountId: string }) {
    const { data: quota, isLoading } = useMessageQuota(accountId);
    const percent = quota?.limit ? Math.min(100, Math.round((quota.used / quota.limit) * 100)) : 0;

    return (
        <Card>
            <CardHeader className="pb-3">
                <CardTitle className="text-base">本月訊息則數</CardTitle>
                <CardDescription>LINE 官方帳號每個月可以免費發的則數有上限，依收到訊息的人數計算（發給 100 人＝100 則）。測試發送也算。</CardDescription>
            </CardHeader>
            <CardContent>
                {isLoading ? (
                    <p className="text-sm text-muted-foreground">查詢中...</p>
                ) : !quota?.available ? (
                    <p className="text-sm text-muted-foreground">暫時查不到剩餘則數（LINE 沒有回應），等一下再重新整理看看。</p>
                ) : quota.limit == null ? (
                    <p className="text-sm">
                        本月已用 <span className="font-semibold tabular-nums">{formatNumber(quota.used)}</span> 則，你的方案沒有上限。
                    </p>
                ) : (
                    <div className="space-y-2">
                        <div className="flex items-baseline justify-between text-sm">
                            <span>
                                已用 <span className="font-semibold tabular-nums">{formatNumber(quota.used)}</span> / {formatNumber(quota.limit)} 則
                            </span>
                            <span className={percent >= 90 ? 'text-destructive font-medium' : 'text-muted-foreground'}>剩 {formatNumber(quota.remaining ?? 0)} 則</span>
                        </div>
                        <div className="h-2 rounded-full bg-muted overflow-hidden" role="progressbar" aria-valuenow={percent} aria-valuemin={0} aria-valuemax={100}>
                            <div className={`h-full ${percent >= 90 ? 'bg-destructive' : 'bg-[#06c755]'}`} style={{ width: `${percent}%` }} />
                        </div>
                    </div>
                )}
            </CardContent>
        </Card>
    );
}
