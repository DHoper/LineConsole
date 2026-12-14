import { Button, Card, Checkbox, Select, Tag, Typography } from 'antd';
import { AlertTriangle, CheckCircle2, ExternalLink, Lock, RefreshCw, XCircle } from 'lucide-react';
import { Link } from 'react-router-dom';

import ResponsiveTable from '@/components/ResponsiveTable';
import { useMessageQuota } from '@/features/broadcasts/api/broadcastsAPI';
import { toast } from '@/libs/ui/toast';

import { type LinePlan, type OfficialAccount, useCheckAccount, useUpdateAccountSetup } from '../api/accountsAPI';
import { type FeatureState, type FeatureStatus, featureStatuses, guessPlan, LINE_LINKS, PLAN_DETAILS, PLAN_LABELS } from '../lib/lineCapabilities';
import { WebhookStatus } from './AccountStatus';
import { LineCostTag } from './LineFeature';

type ItemState = 'done' | 'todo' | 'info';

function StateIcon({ state }: { state: ItemState | FeatureState }) {
    if (state === 'done' || state === 'ok') return <CheckCircle2 size={18} className="shrink-0 text-[#05A046]" aria-label="完成" />;
    if (state === 'locked') return <Lock size={18} className="shrink-0 text-[#cf1322]" aria-label="被鎖住" />;
    if (state === 'todo' || state === 'warn') return <AlertTriangle size={18} className="shrink-0 text-[#d48806]" aria-label="要處理" />;
    return <XCircle size={18} className="shrink-0 text-black/30" aria-label="未完成" />;
}

function Item({ state, title, children }: { state: ItemState; title: React.ReactNode; children?: React.ReactNode }) {
    return (
        <li className="flex gap-3 py-3 first:pt-0 last:pb-0">
            <StateIcon state={state} />
            <div className="min-w-0 flex-1 space-y-1.5">
                <div className="font-medium">{title}</div>
                {children && <div className="space-y-2 text-sm text-black/65 dark:text-white/65">{children}</div>}
            </div>
        </li>
    );
}

const ManagerLink = ({ children = '打開 LINE 官方帳號後台' }: { children?: React.ReactNode }) => (
    <a href={LINE_LINKS.manager} target="_blank" rel="noreferrer" className="inline-flex items-center gap-1 underline">
        {children}
        <ExternalLink size={14} />
    </a>
);

const planOptions = (['Light', 'Standard', 'Pro'] as const).map((p) => ({
    value: p,
    label: (
        <span>
            {PLAN_LABELS[p]}
            <span className="ms-2 text-xs text-black/45">{PLAN_DETAILS[p]}</span>
        </span>
    ),
}));

/** 帳號設定檢查：店家在 LINE 那邊要做的事一項一項列出來，再列出這個帳號每個功能能不能用、要不要錢 */
export default function AccountSetupCheck({ account, canManage }: { account: OfficialAccount; canManage: boolean }) {
    const { data: quota } = useMessageQuota(account.id);
    const check = useCheckAccount();
    const setup = useUpdateAccountSetup();
    const suggested = guessPlan(quota);
    const features = featureStatuses({ account, quota });
    const webhookOk = account.webhookStatus === 'Configured';

    const save = (input: { plan?: LinePlan; lineAutoReplyOffConfirmed?: boolean }) =>
        setup.mutate({ id: account.id, ...input }, { onSuccess: () => toast.success('已儲存') });

    return (
        <div className="grid grid-cols-1 gap-4">
            <Card title="帳號設定檢查" extra={<Typography.Text type="secondary" className="text-xs">{account.channelName}</Typography.Text>}>
                <ol className="divide-y divide-black/5 dark:divide-white/10" aria-label="帳號設定檢查">
                    <Item state="done" title="已連上 LINE（Messaging API）">
                        {account.basicId ? `官方帳號 ${account.basicId}` : null}
                    </Item>

                    <Item state={webhookOk ? 'done' : 'todo'} title="Webhook：讓 LINE 把好友的訊息轉給我們">
                        <WebhookStatus account={account} canManage={canManage} />
                    </Item>

                    <Item
                        state={account.lineAutoReplyOffConfirmed ? 'done' : 'todo'}
                        title="關掉 LINE 自己的自動回應和歡迎訊息"
                    >
                        <p>
                            不關的話，好友傳訊息會同時收到 LINE 的回覆和我們的回覆。到 LINE 官方帳號後台 →「設定」→「回應設定」：
                            「Webhook」打開，「自動回應訊息」和「加入好友的歡迎訊息」關掉。（LINE 沒有提供查詢方式，所以要請你自己確認。）
                        </p>
                        <div className="flex flex-wrap items-center gap-x-4 gap-y-2">
                            <ManagerLink />
                            <Checkbox
                                checked={account.lineAutoReplyOffConfirmed}
                                disabled={!canManage || setup.isPending}
                                onChange={(e) => save({ lineAutoReplyOffConfirmed: e.target.checked })}
                            >
                                我已經關掉了
                            </Checkbox>
                        </div>
                    </Item>

                    <Item state={account.plan === 'Unknown' ? 'todo' : 'done'} title="你在 LINE 選的方案">
                        <p>方案決定每個月能免費發幾則推播。自動回覆、歡迎訊息、圖文選單不扣則數，所有方案都能用。</p>
                        <div className="flex flex-wrap items-center gap-2">
                            <Select<LinePlan>
                                aria-label="LINE 方案"
                                className="min-w-64"
                                placeholder="選擇方案"
                                value={account.plan === 'Unknown' ? undefined : account.plan}
                                disabled={!canManage || setup.isPending}
                                options={planOptions}
                                onChange={(plan) => save({ plan })}
                            />
                            {suggested && account.plan === 'Unknown' && canManage && (
                                <Button size="small" onClick={() => save({ plan: suggested })}>
                                    LINE 顯示每月 {quota?.limit?.toLocaleString()} 則，應該是「{PLAN_LABELS[suggested]}」，套用
                                </Button>
                            )}
                            {suggested && account.plan !== 'Unknown' && suggested !== account.plan && (
                                <Typography.Text type="warning" className="text-xs">
                                    LINE 顯示每月 {quota?.limit?.toLocaleString()} 則，跟「{PLAN_LABELS[account.plan]}」不太一樣，要不要再確認？
                                </Typography.Text>
                            )}
                        </div>
                        <p className="text-xs">
                            不確定？到 LINE 官方帳號後台的「設定」裡找帳務、方案的頁面，可以看目前方案，想升級也是在那裡。
                        </p>
                    </Item>

                    <Item
                        state={account.followersApiAvailable ? 'done' : 'info'}
                        title={
                            <span className="inline-flex flex-wrap items-center gap-2">
                                認證帳號
                                {account.followersApiAvailable === true && <Tag color="green">已認證</Tag>}
                                {account.followersApiAvailable === false && <Tag>未認證（不影響大部分功能）</Tag>}
                                {account.followersApiAvailable == null && <Tag>還沒檢查</Tag>}
                            </span>
                        }
                    >
                        <p>
                            只差在「匯入綁定前的舊好友」：LINE 只讓認證帳號讀舊好友名單。沒認證的話，好友之後傳訊息、點選單也會自動進名單。
                            想申請：在 LINE 官方帳號後台的「設定」→ 帳號設定裡申請認證帳號（免費，LINE 要審核）。
                        </p>
                        <Button
                            size="small"
                            icon={<RefreshCw size={14} className={check.isPending ? 'animate-spin' : ''} />}
                            disabled={check.isPending}
                            onClick={() =>
                                check.mutate(account.id, {
                                    onSuccess: (res) =>
                                        toast.success(res.data?.followersApiAvailable ? '檢查完成：是認證帳號' : '檢查完成：還不是認證帳號'),
                                })
                            }
                        >
                            重新向 LINE 檢查
                        </Button>
                    </Item>
                </ol>
            </Card>

            <Card title="這個帳號能用的功能">
                <Typography.Paragraph type="secondary" className="text-sm">
                    橘色「扣 LINE 則數」的功能會用到 LINE 方案的每月則數，其他都不會花到 LINE 的錢。
                    <Lock size={12} className="mx-0.5 inline text-[#cf1322]" />
                    表示要先到 LINE 那邊開通或設定。
                </Typography.Paragraph>
                <ResponsiveTable<FeatureStatus>
                    rowKey="key"
                    size="small"
                    pagination={false}
                    scroll={undefined}
                    tableLayout="fixed"
                    dataSource={features}
                    columns={[
                        {
                            title: '功能',
                            dataIndex: 'name',
                            width: 230,
                            render: (_, f) => (
                                <span className="inline-flex items-center gap-2 font-medium">
                                    <StateIcon state={f.state} />
                                    <Link to={f.path}>{f.name}</Link>
                                </span>
                            ),
                        },
                        { title: 'LINE 費用', dataIndex: 'cost', width: 190, render: (_, f) => <LineCostTag cost={f.cost} /> },
                        {
                            title: '說明',
                            dataIndex: 'reason',
                            render: (_, f) => (
                                <div className="space-y-1 text-sm">
                                    <p>{f.reason}</p>
                                    {f.state !== 'ok' && f.fix && <p className="text-black/55 dark:text-white/55">怎麼解決：{f.fix}</p>}
                                </div>
                            ),
                        },
                    ]}
                    mobileCard={(f) => (
                        <div className="space-y-1.5 rounded-lg border border-black/5 p-3 dark:border-white/10">
                            <div className="flex items-center justify-between gap-2">
                                <span className="inline-flex items-center gap-2 font-medium">
                                    <StateIcon state={f.state} />
                                    <Link to={f.path}>{f.name}</Link>
                                </span>
                                <LineCostTag cost={f.cost} />
                            </div>
                            <p className="text-sm">{f.reason}</p>
                            {f.state !== 'ok' && f.fix && <p className="text-sm text-black/55">怎麼解決：{f.fix}</p>}
                        </div>
                    )}
                />
            </Card>
        </div>
    );
}
