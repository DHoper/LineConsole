import { Button, Card, Descriptions, Flex, Modal, Skeleton, Steps, Tag, Typography } from 'antd';
import { Check, ExternalLink, Plus, Trash2 } from 'lucide-react';
import { useState } from 'react';

import Page from '@/components/Page';
import { useAuth } from '@/features/auth/stores/useAuth';
import { toast } from '@/libs/ui/toast';

import { type OfficialAccount, useAccounts, useDeleteAccount } from '../api/accountsAPI';
import AccountSetupCheck from '../components/AccountSetupCheck';
import { FollowerImport } from '../components/AccountStatus';
import AddAccountDialog from '../components/AddAccountDialog';
import { LINE_LINKS, PLAN_LABELS } from '../lib/lineCapabilities';
import { useCurrentAccount, useCurrentAccountStore } from '../stores/currentAccount';

const dateFormat = new Intl.DateTimeFormat('zh-TW', { year: 'numeric', month: '2-digit', day: '2-digit' });

const ExtLink = ({ href, children }: { href: string; children: React.ReactNode }) => (
    <a href={href} target="_blank" rel="noreferrer" className="inline-flex items-center gap-1 underline">
        {children}
        <ExternalLink className="h-3.5 w-3.5" />
    </a>
);

/** 第一次綁定的步驟說明（新手引導）：依店家現在的狀況分岔 */
export function OnboardingSteps({ canManage, addButton }: { canManage: boolean; addButton: React.ReactNode }) {
    const steps = [
        {
            title: '先有一個 LINE 官方帳號',
            content: (
                <span>
                    已經有就跳過。還沒有的話，到 <ExtLink href={LINE_LINKS.manager}>LINE Official Account Manager</ExtLink> 免費開一個，方案選「輕用量」（免費）就能開始。
                </span>
            ),
        },
        {
            title: '在官方帳號後台啟用 Messaging API',
            content: '在 LINE Official Account Manager →「設定」→「Messaging API」按「啟用」，第一次會請你建立或選一個「提供者（Provider）」，填店名就好。已經啟用過就跳過。',
        },
        {
            title: '到 LINE Developers 複製三個值',
            content: (
                <span>
                    用同一個 LINE 帳號登入 <ExtLink href={LINE_LINKS.developers}>LINE Developers</ExtLink>，點進剛剛的 Provider 和官方帳號：「Basic settings」頁有
                    Channel ID、Channel secret；「Messaging API」頁最下面有 Channel access token（long-lived），沒有就按「Issue」。
                </span>
            ),
        },
        {
            title: '貼到這裡',
            content: '我們會向 LINE 確認，接著自動設定 Webhook、檢查是不是認證帳號、匯入好友（認證帳號才能匯入舊好友）。',
        },
        {
            title: '回 LINE 後台關掉 LINE 自己的自動回應',
            content: '在「設定」→「回應設定」：Webhook 打開，「自動回應訊息」「加入好友的歡迎訊息」關掉，不然好友會收到兩份回覆。綁定後頁面上會有檢查清單提醒你。',
        },
    ];
    return (
        <Card>
            <div className="space-y-6">
                <div className="space-y-1 text-center">
                    <Typography.Title level={4} style={{ margin: 0 }}>
                        綁定你的第一個 LINE 官方帳號
                    </Typography.Title>
                    <Typography.Text type="secondary">大約 5 分鐘。輕用量（免費）、中用量、高用量都能綁，認證或沒認證都可以。</Typography.Text>
                </div>
                <Steps direction="vertical" current={-1} items={steps} />
                <Flex vertical align="center" gap={8}>
                    {canManage ? addButton : <Typography.Text type="secondary">請店家的擁有者或管理員綁定官方帳號。</Typography.Text>}
                </Flex>
            </div>
        </Card>
    );
}

/** 官方帳號管理：列表、新增（向 LINE 驗證、自動設定 Webhook、匯入好友）、切換、解除綁定 */
export default function AccountsPage() {
    const { can } = useAuth();
    const canManage = can('Admin');
    const { data: accounts = [], isLoading } = useAccounts();
    const current = useCurrentAccount();
    const setAccountId = useCurrentAccountStore((s) => s.setAccountId);
    const remove = useDeleteAccount();
    const [confirming, setConfirming] = useState<OfficialAccount | null>(null);

    const addButton = (
        <Button type="primary" icon={<Plus size={16} />}>
            新增官方帳號
        </Button>
    );

    return (
        <Page
            title="LINE 官方帳號"
            description="一個後台可以管理多個官方帳號；上方的下拉選單切換目前操作的帳號。"
            extra={canManage && accounts.length > 0 && <AddAccountDialog trigger={addButton} />}
        >
            {isLoading ? (
                <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
                    <Card>
                        <Skeleton active />
                    </Card>
                    <Card>
                        <Skeleton active />
                    </Card>
                </div>
            ) : accounts.length === 0 ? (
                <OnboardingSteps canManage={canManage} addButton={<AddAccountDialog trigger={addButton} />} />
            ) : (
                <div className="space-y-4">
                    {current && <AccountSetupCheck key={current.id} account={current} canManage={canManage} />}
                    <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
                        {accounts.map((a) => {
                            const isCurrent = a.id === current?.id;
                            return (
                                <Card
                                    key={a.id}
                                    title={
                                        <div className="min-w-0 py-1">
                                            <h2 className="truncate text-base font-semibold">{a.channelName}</h2>
                                            <div className="text-sm font-normal text-muted-foreground">{a.basicId ?? '（沒有 @ID）'}</div>
                                        </div>
                                    }
                                    extra={isCurrent && <Tag color="green">目前使用中</Tag>}
                                    className="h-full"
                                >
                                    <div className="space-y-3">
                                        <Descriptions
                                            size="small"
                                            column={1}
                                            colon={false}
                                            styles={{ label: { width: 96 } }}
                                            items={[
                                                { key: 'id', label: 'Channel ID', children: <span className="font-mono">{a.channelId}</span> },
                                                { key: 'date', label: '綁定日期', children: dateFormat.format(new Date(a.createdAt)) },
                                                { key: 'plan', label: 'LINE 方案', children: PLAN_LABELS[a.plan] },
                                                {
                                                    key: 'status',
                                                    label: '狀態',
                                                    children: (
                                                        <Flex wrap gap={4}>
                                                            <Tag color={a.webhookStatus === 'Configured' ? 'green' : 'orange'}>
                                                                {a.webhookStatus === 'Configured' ? 'Webhook 已連線' : 'Webhook 未連線'}
                                                            </Tag>
                                                            {a.followersApiAvailable && <Tag color="green">認證帳號</Tag>}
                                                            {!a.lineAutoReplyOffConfirmed && <Tag color="orange">LINE 自動回應未確認關閉</Tag>}
                                                        </Flex>
                                                    ),
                                                },
                                            ]}
                                        />
                                        <FollowerImport account={a} canManage={canManage} />
                                        <Flex wrap gap={8} justify="flex-end" className="pt-1">
                                            {canManage && (
                                                <Button danger type="text" icon={<Trash2 size={16} />} onClick={() => setConfirming(a)}>
                                                解除綁定
                                                </Button>
                                            )}
                                            <Button disabled={isCurrent} icon={<Check size={16} />} onClick={() => setAccountId(a.id)}>
                                                {isCurrent ? '使用中' : '切換到這個帳號'}
                                            </Button>
                                        </Flex>
                                    </div>
                                </Card>
                            );
                        })}
                    </div>
                </div>
            )}

            <Modal
                open={!!confirming}
                title={`解除綁定「${confirming?.channelName ?? ''}」？`}
                onCancel={() => setConfirming(null)}
                cancelText="取消"
                okText="解除綁定"
                okButtonProps={{ danger: true, disabled: remove.isPending, loading: remove.isPending }}
                onOk={() =>
                    confirming &&
                    remove.mutate(confirming.id, {
                        onSuccess: () => {
                            toast.success('已解除綁定');
                            setConfirming(null);
                        },
                    })
                }
            >
                <Typography.Paragraph type="secondary" className="!mb-0">
                    會刪掉這個後台裡的帳號資料、圖文選單紀錄和排程。LINE 上的圖文選單不會被刪，官方帳號本身也不受影響。
                </Typography.Paragraph>
            </Modal>
        </Page>
    );
}
