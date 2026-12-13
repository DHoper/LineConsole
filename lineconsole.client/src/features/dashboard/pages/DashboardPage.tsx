import { Alert, Button, Card, Empty, Skeleton, Statistic, Typography } from 'antd';
import { ArrowRight, Table2 } from 'lucide-react';
import { useState } from 'react';
import { useNavigate } from 'react-router-dom';

import Page from '@/components/Page';
import ResponsiveTable from '@/components/ResponsiveTable';
import { useCurrentAccount } from '@/features/accounts/stores/currentAccount';
import { type DailyFriendStat, useDashboard } from '@/features/friends/api/friendsAPI';
import { formatNumber, formatSigned } from '@/features/friends/utils/format';
import { useSystemInfo } from '@/features/system/api/systemAPI';

import { FOLLOW_COLOR, UNFOLLOW_COLOR } from '../components/chartUtils';
import DailyChangeChart from '../components/DailyChangeChart';
import DemoWebhookPanel from '../components/DemoWebhookPanel';
import FriendTrendChart from '../components/FriendTrendChart';

/** 30 天的淨增：今天的人數 − 第一天開始前的人數 */
const netChange = (daily: DailyFriendStat[]) =>
    daily.length ? daily[daily.length - 1].following - (daily[0].following - daily[0].follows + daily[0].unfollows) : 0;

function StatTile({ label, value, hint, hero }: { label: string; value: string; hint?: string; hero?: boolean }) {
    return (
        <Card size="small" className="h-full" styles={{ body: { padding: '12px 16px' } }}>
            <Statistic
                title={label}
                value={value}
                styles={{ content: { fontSize: hero ? 32 : 24, fontWeight: 600, lineHeight: 1.25, fontVariantNumeric: 'tabular-nums' } }}
            />
            {hint && (
                <Typography.Text type="secondary" className="text-xs">
                    {hint}
                </Typography.Text>
            )}
        </Card>
    );
}

function LegendItem({ color, label }: { color: string; label: string }) {
    return (
        <span className="inline-flex items-center gap-1.5 text-xs text-muted-foreground">
            <span className="h-2.5 w-2.5 rounded-[2px]" style={{ background: color }} />
            {label}
        </span>
    );
}

/** 卡片內容最上面一行灰字說明（antd 卡片標題只有一行，說明放這裡） */
function CardHint({ children }: { children: React.ReactNode }) {
    return <div className="mb-3 text-xs text-muted-foreground">{children}</div>;
}

const dailyColumns = [
    { title: '日期', dataIndex: 'date', key: 'date', render: (v: string) => <span className="tabular-nums">{v}</span> },
    { title: '新增', dataIndex: 'follows', key: 'follows', align: 'right' as const, render: (v: number) => <span className="tabular-nums">{v}</span> },
    { title: '封鎖', dataIndex: 'unfollows', key: 'unfollows', align: 'right' as const, render: (v: number) => <span className="tabular-nums">{v}</span> },
    {
        title: '淨增',
        key: 'net',
        align: 'right' as const,
        render: (_: unknown, d: DailyFriendStat) => <span className="tabular-nums">{formatSigned(d.follows - d.unfollows)}</span>,
    },
    { title: '好友人數', dataIndex: 'following', key: 'following', align: 'right' as const, render: (v: number) => <span className="tabular-nums">{formatNumber(v)}</span> },
];

export default function DashboardPage() {
    const account = useCurrentAccount();
    const accountId = account?.id ?? '';
    const { data, isLoading, isError, isFetching } = useDashboard(accountId);
    const { data: system } = useSystemInfo();
    const [showTable, setShowTable] = useState(false);
    const navigate = useNavigate();

    if (!account) {
        return (
            <Page title="概覽" description="好友人數、每天新增和封鎖，一眼看清楚">
                <Card>
                    <Empty description="還沒有綁定 LINE 官方帳號，綁好之後這裡就會出現好友的統計">
                        <Button type="primary" onClick={() => navigate('/accounts')}>
                            去綁定官方帳號
                        </Button>
                    </Empty>
                </Card>
            </Page>
        );
    }

    return (
        <Page title="概覽" description={`官方帳號：${account.channelName}・統計以台北時間計算，資料來自 LINE Webhook`} width="wide">
            {isLoading ? (
                <div className="space-y-4">
                    <div className="grid grid-cols-2 gap-4 lg:grid-cols-4">
                        {[0, 1, 2, 3].map((i) => (
                            <Card key={i} size="small">
                                <Skeleton active paragraph={{ rows: 1 }} />
                            </Card>
                        ))}
                    </div>
                    <Card>
                        <Skeleton active paragraph={{ rows: 6 }} />
                    </Card>
                </div>
            ) : isError || !data ? (
                <Alert type="error" showIcon title="讀取概覽失敗" description="請重新整理頁面再試一次；一直不行的話，請稍後再來看看。" />
            ) : (
                // 重抓時保留上一份畫面、只降低不透明度，不閃空白
                <div className={`space-y-4 md:space-y-6 transition-opacity ${isFetching ? 'opacity-70' : ''}`}>
                    <div className="grid grid-cols-2 gap-3 md:gap-4 lg:grid-cols-4">
                        <StatTile hero label="好友人數" value={formatNumber(data.following)} hint={`近 30 天 ${formatSigned(netChange(data.daily))}`} />
                        <StatTile label="今天新增" value={formatNumber(data.followsToday)} hint="加入或解除封鎖" />
                        <StatTile label="今天封鎖" value={formatNumber(data.unfollowsToday)} />
                        <StatTile label="累計封鎖" value={formatNumber(data.blocked)} hint="目前是封鎖狀態的人數" />
                    </div>

                    <Card
                        title="好友人數"
                        extra={
                            <Button type="text" size="small" icon={<Table2 size={16} />} onClick={() => setShowTable((v) => !v)} aria-pressed={showTable}>
                                {showTable ? '隱藏表格' : '以表格檢視'}
                            </Button>
                        }
                    >
                        <CardHint>近 30 天，每天結束時的人數</CardHint>
                        <FriendTrendChart daily={data.daily} />
                    </Card>

                    <Card title="每日新增與封鎖">
                        <div className="mb-3 flex flex-wrap gap-x-4 gap-y-1">
                            <LegendItem color={FOLLOW_COLOR} label="新增好友（基準線以上）" />
                            <LegendItem color={UNFOLLOW_COLOR} label="封鎖（基準線以下）" />
                        </div>
                        <DailyChangeChart daily={data.daily} />
                    </Card>

                    {showTable && (
                        <Card title="每日明細">
                            <ResponsiveTable<DailyFriendStat>
                                size="small"
                                rowKey="date"
                                columns={dailyColumns}
                                dataSource={[...data.daily].reverse()}
                                pagination={false}
                                mobileCard={(d) => (
                                    <Card size="small">
                                        <div className="mb-1 font-medium tabular-nums">{d.date}</div>
                                        <div className="grid grid-cols-4 gap-2 text-center text-xs">
                                            <div>
                                                <div className="text-muted-foreground">新增</div>
                                                <div className="tabular-nums">{d.follows}</div>
                                            </div>
                                            <div>
                                                <div className="text-muted-foreground">封鎖</div>
                                                <div className="tabular-nums">{d.unfollows}</div>
                                            </div>
                                            <div>
                                                <div className="text-muted-foreground">淨增</div>
                                                <div className="tabular-nums">{formatSigned(d.follows - d.unfollows)}</div>
                                            </div>
                                            <div>
                                                <div className="text-muted-foreground">好友人數</div>
                                                <div className="tabular-nums">{formatNumber(d.following)}</div>
                                            </div>
                                        </div>
                                    </Card>
                                )}
                            />
                        </Card>
                    )}

                    <div className="grid grid-cols-1 gap-4 lg:grid-cols-3">
                        <Card title="圖文選單" className="h-full">
                            <div className="grid grid-cols-3 gap-2 text-center">
                                <Statistic title="選單" value={data.richMenuCount} />
                                <Statistic title="待執行排程" value={data.pendingSchedules} />
                                <Statistic title="進行中" value={data.activeSchedules} />
                            </div>
                            <Button block className="mt-4" icon={<ArrowRight size={16} />} iconPlacement="end" onClick={() => navigate('/rich-menu')}>
                                管理圖文選單
                            </Button>
                        </Card>
                        <div className="lg:col-span-2">
                            {system?.mode === 'Demo' ? (
                                <DemoWebhookPanel accountId={accountId} />
                            ) : (
                                <Card title="Webhook 設定" className="h-full">
                                    <Typography.Paragraph type="secondary">
                                        在 LINE Developers 把 Webhook URL 設成下面的網址並開啟「Use webhook」，好友的加入、封鎖、訊息就會即時進來。
                                    </Typography.Paragraph>
                                    <Typography.Paragraph copyable={{ text: `${window.location.origin}/api/webhooks/line/${accountId}` }} className="!mb-0">
                                        <code className="break-all rounded-md bg-muted px-3 py-2 text-xs">{`${window.location.origin}/api/webhooks/line/${accountId}`}</code>
                                    </Typography.Paragraph>
                                </Card>
                            )}
                        </div>
                    </div>
                </div>
            )}
        </Page>
    );
}
