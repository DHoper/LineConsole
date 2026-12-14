import { Alert, Button, Card, Empty, Flex, Progress, Skeleton, Statistic, Typography } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import { Plus } from 'lucide-react';
import { useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';

import Page from '@/components/Page';
import ResponsiveTable from '@/components/ResponsiveTable';
import { FeatureNotice, LineCostTag } from '@/features/accounts/components/LineFeature';
import { PLAN_DETAILS, PLAN_LABELS } from '@/features/accounts/lib/lineCapabilities';
import { useFeatureStatus } from '@/features/accounts/lib/useLineFeatures';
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
    const broadcastStatus = useFeatureStatus('broadcast');

    if (!account) return <NoAccount title="推播訊息" />;

    // 「新增」直接建一則空白草稿再打開編輯：之後的儲存、測試、發送都對同一則操作
    const create = () =>
        save.mutate(
            { input: { name: '', audience: 'All', segmentId: null, messages: [newMessage('text')], trackClicks: true, clickTagId: null } },
            { onSuccess: (res) => res.data && navigate(`/broadcasts/${res.data.id}`) },
        );

    const items = data?.items ?? [];
    const open = (b: Broadcast) => navigate(`/broadcasts/${b.id}`);

    const columns: ColumnsType<Broadcast> = [
        {
            title: '名稱',
            key: 'name',
            ellipsis: true,
            render: (_, b) => (
                <Link to={`/broadcasts/${b.id}`} onClick={(e) => e.stopPropagation()} className="font-medium">
                    {b.name}
                </Link>
            ),
        },
        { title: '狀態', key: 'status', width: 110, render: (_, b) => <BroadcastStatusBadge broadcast={b} /> },
        { title: '對象', key: 'audience', ellipsis: true, render: (_, b) => <Typography.Text type="secondary">{audienceText(b)}</Typography.Text> },
        {
            title: '時間',
            key: 'time',
            render: (_, b) => (
                <Typography.Text type="secondary" className="whitespace-nowrap">
                    {timeText(b)}
                </Typography.Text>
            ),
        },
        { title: '送出', key: 'sent', align: 'right', render: (_, b) => <span className="tabular-nums">{started(b) ? formatNumber(b.sentCount) : '—'}</span> },
        {
            title: '點擊',
            key: 'clicks',
            align: 'right',
            render: (_, b) => <span className="tabular-nums">{b.trackClicks && started(b) ? formatNumber(b.clicks) : '—'}</span>,
        },
    ];

    return (
        <Page
            title="推播訊息"
            description="發訊息給全部好友或某個分眾，可以立即發送或預約時間。網址會自動換成追蹤連結，看得到有多少人點。"
            extra={
                <Flex align="center" gap={8} wrap>
                    <LineCostTag cost="line" />
                    <Button type="primary" icon={<Plus size={16} />} loading={save.isPending} onClick={create}>
                        新增推播
                    </Button>
                </Flex>
            }
        >
            <FeatureNotice status={broadcastStatus} />
            <QuotaCard accountId={accountId} />

            <Card title="所有推播" styles={{ body: { paddingTop: 8 } }}>
                <ResponsiveTable<Broadcast>
                    rowKey="id"
                    columns={columns}
                    dataSource={items}
                    loading={isLoading}
                    onRow={(b) => ({ onClick: () => open(b), className: 'cursor-pointer' })}
                    locale={{
                        emptyText: isLoading ? ' ' : (
                            <Empty className="py-6" description="還沒有推播。按右上角「新增推播」開始寫第一則。">
                                <Button type="primary" icon={<Plus size={16} />} loading={save.isPending} onClick={create}>
                                    新增推播
                                </Button>
                            </Empty>
                        ),
                    }}
                    pagination={
                        (data?.total ?? 0) > PAGE_SIZE
                            ? { current: page, pageSize: PAGE_SIZE, total: data?.total ?? 0, onChange: setPage, showSizeChanger: false }
                            : false
                    }
                    mobileCard={(b) => (
                        <Card size="small" hoverable onClick={() => open(b)}>
                            <Flex justify="space-between" align="start" gap={8}>
                                <Link to={`/broadcasts/${b.id}`} onClick={(e) => e.stopPropagation()} className="min-w-0 truncate font-medium">
                                    {b.name}
                                </Link>
                                <BroadcastStatusBadge broadcast={b} />
                            </Flex>
                            <div className="mt-1 space-y-0.5 text-xs text-gray-500">
                                <div className="truncate">{audienceText(b)}</div>
                                <div>{timeText(b)}</div>
                            </div>
                            {started(b) && (
                                <Flex gap={16} className="mt-2 text-sm">
                                    <span>
                                        送出 <span className="font-medium tabular-nums">{formatNumber(b.sentCount)}</span>
                                    </span>
                                    {b.trackClicks && (
                                        <span>
                                            點擊 <span className="font-medium tabular-nums">{formatNumber(b.clicks)}</span>
                                        </span>
                                    )}
                                </Flex>
                            )}
                        </Card>
                    )}
                />
            </Card>
        </Page>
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
    const account = useCurrentAccount();
    const plan = account?.plan ?? 'Unknown';
    const percent = quota?.limit ? Math.min(100, Math.round((quota.used / quota.limit) * 100)) : 0;
    const low = percent >= 90;

    return (
        <Card title="本月訊息則數">
            <Typography.Paragraph type="secondary" className="text-sm">
                LINE 官方帳號每個月可以免費發的則數有上限，依收到訊息的人數計算（發給 100 人＝100 則）。測試發送也算。自動回覆、歡迎訊息不算。
            </Typography.Paragraph>
            <Typography.Paragraph className="text-sm">
                你的 LINE 方案：
                {plan === 'Unknown' ? (
                    <Link to="/accounts">還沒選，到「官方帳號」頁選一下</Link>
                ) : (
                    <span className="font-medium">
                        {PLAN_LABELS[plan]}（{PLAN_DETAILS[plan]}）
                    </span>
                )}
            </Typography.Paragraph>
            {isLoading ? (
                <Skeleton active paragraph={{ rows: 1 }} title={false} />
            ) : !quota?.available ? (
                <Alert type="warning" showIcon title="暫時查不到剩餘則數（LINE 沒有回應），等一下再重新整理看看。" />
            ) : quota.limit == null ? (
                <Flex wrap gap={32} align="end">
                    <Statistic title="本月已用" value={quota.used} formatter={(v) => formatNumber(Number(v))} suffix="則" />
                    <Typography.Text>你的方案沒有上限。</Typography.Text>
                </Flex>
            ) : (
                <div className="space-y-3">
                    <div className="grid grid-cols-1 sm:grid-cols-[auto_1fr] gap-4 sm:gap-10 sm:items-end">
                        <Statistic
                            title="本月剩餘則數"
                            value={quota.remaining ?? 0}
                            formatter={(v) => formatNumber(Number(v))}
                            suffix="則"
                            styles={{ content: { fontSize: 36, fontWeight: 600, color: low ? '#cf1322' : '#05A046' } }}
                        />
                        <Typography.Text type="secondary" className="sm:pb-2">
                            已用 <span className="font-semibold tabular-nums text-black/85 dark:text-white/85">{formatNumber(quota.used)}</span> /{' '}
                            {formatNumber(quota.limit)} 則
                        </Typography.Text>
                    </div>
                    <Progress
                        percent={percent}
                        showInfo={false}
                        strokeColor={low ? '#cf1322' : '#05A046'}
                        aria-valuenow={percent}
                        aria-valuemin={0}
                        aria-valuemax={100}
                    />
                    {low && (
                        <Alert
                            type="warning"
                            showIcon
                            title={
                                plan === 'Light'
                                    ? '這個月的則數快用完了。輕用量不能加購，用完要等下個月 1 號；急的話可以到 LINE 官方帳號後台升級中用量。'
                                    : '這個月的則數快用完了，超過的部分會發送失敗。可以縮小發送對象，或到 LINE 官方帳號後台調高加購上限。'
                            }
                        />
                    )}
                </div>
            )}
        </Card>
    );
}
