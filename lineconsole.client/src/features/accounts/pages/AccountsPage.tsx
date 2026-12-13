import { Check, ExternalLink, Plus, Trash2 } from 'lucide-react';
import { useState } from 'react';
import { toast } from 'sonner';

import { Badge } from '@/components/ui/badge';
import { Button } from '@/components/ui/button';
import { Dialog, DialogContent, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { useAuth } from '@/features/auth/stores/useAuth';

import { type OfficialAccount, useAccounts, useDeleteAccount } from '../api/accountsAPI';
import { FollowerImport, WebhookStatus } from '../components/AccountStatus';
import AddAccountDialog from '../components/AddAccountDialog';
import { useCurrentAccount, useCurrentAccountStore } from '../stores/currentAccount';

const dateFormat = new Intl.DateTimeFormat('zh-TW', { year: 'numeric', month: '2-digit', day: '2-digit' });

/** 第一次綁定的步驟說明（新手引導） */
function OnboardingSteps({ canManage, addButton }: { canManage: boolean; addButton: React.ReactNode }) {
    const steps = [
        {
            title: '到 LINE Developers 開好 Messaging API',
            body: '用管理官方帳號的 LINE 帳號登入 LINE Developers，選你的官方帳號對應的 Provider，建立（或打開）Messaging API channel。',
        },
        {
            title: '複製三個值',
            body: 'Basic settings 頁面的「Channel ID」「Channel secret」，以及 Messaging API 頁面最下面的「Channel access token（long-lived）」，沒有就按 Issue 產生。',
        },
        {
            title: '貼到這裡，其他交給我們',
            body: '我們會先向 LINE 確認，接著自動幫你設定 Webhook、匯入現有好友（認證帳號才能匯入）。',
        },
    ];
    return (
        <div className="rounded-lg border bg-white p-6 space-y-6">
            <div className="text-center space-y-1">
                <h2 className="text-lg font-semibold">綁定你的第一個 LINE 官方帳號</h2>
                <p className="text-sm text-muted-foreground">大約 3 分鐘，跟著下面三步做就好</p>
            </div>
            <ol className="grid gap-4 md:grid-cols-3">
                {steps.map((s, i) => (
                    <li key={s.title} className="rounded-md border p-4 space-y-2">
                        <span className="inline-flex h-7 w-7 items-center justify-center rounded-full bg-primary text-sm font-bold text-primary-foreground">{i + 1}</span>
                        <p className="font-medium">{s.title}</p>
                        <p className="text-sm text-muted-foreground">{s.body}</p>
                    </li>
                ))}
            </ol>
            <div className="flex flex-col items-center gap-2">
                {canManage ? addButton : <p className="text-sm text-muted-foreground">請店家的擁有者或管理員綁定官方帳號。</p>}
                <a href="https://developers.line.biz/console/" target="_blank" rel="noreferrer" className="text-sm text-primary underline inline-flex items-center gap-1">
                    打開 LINE Developers
                    <ExternalLink className="w-3.5 h-3.5" />
                </a>
            </div>
        </div>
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
        <Button>
            <Plus className="w-4 h-4 mr-2" />
            新增官方帳號
        </Button>
    );

    return (
        <div className="p-6 space-y-6 max-w-5xl mx-auto">
            <div className="flex items-start justify-between gap-4">
                <div>
                    <h1 className="text-2xl font-bold">LINE 官方帳號</h1>
                    <p className="text-sm text-muted-foreground mt-1">
                        一個後台可以管理多個官方帳號；上方的下拉選單切換目前操作的帳號。
                    </p>
                </div>
                {canManage && accounts.length > 0 && <AddAccountDialog trigger={addButton} />}
            </div>

            {isLoading ? (
                <p className="text-sm text-muted-foreground">載入中...</p>
            ) : accounts.length === 0 ? (
                <OnboardingSteps canManage={canManage} addButton={<AddAccountDialog trigger={addButton} />} />
            ) : (
                <div className="grid gap-4 sm:grid-cols-2">
                    {accounts.map((a) => {
                        const isCurrent = a.id === current?.id;
                        return (
                            <div key={a.id} className="border rounded-lg bg-white p-5 space-y-3 shadow-sm">
                                <div className="flex items-start justify-between gap-2">
                                    <div className="min-w-0">
                                        <h2 className="font-semibold truncate">{a.channelName}</h2>
                                        <p className="text-sm text-muted-foreground">{a.basicId ?? '（沒有 @ID）'}</p>
                                    </div>
                                    {isCurrent && <Badge>目前使用中</Badge>}
                                </div>
                                <dl className="text-xs text-muted-foreground grid grid-cols-[auto_1fr] gap-x-3 gap-y-1">
                                    <dt>Channel ID</dt>
                                    <dd className="font-mono">{a.channelId}</dd>
                                    <dt>綁定日期</dt>
                                    <dd>{dateFormat.format(new Date(a.createdAt))}</dd>
                                </dl>
                                <WebhookStatus account={a} canManage={canManage} />
                                <FollowerImport accountId={a.id} canManage={canManage} />
                                <div className="flex gap-2 pt-1">
                                    <Button size="sm" variant="outline" disabled={isCurrent} onClick={() => setAccountId(a.id)}>
                                        <Check className="w-4 h-4 mr-1" />
                                        {isCurrent ? '使用中' : '切換到這個帳號'}
                                    </Button>
                                    {canManage && (
                                        <Button size="sm" variant="ghost" className="text-destructive" onClick={() => setConfirming(a)}>
                                            <Trash2 className="w-4 h-4 mr-1" />
                                            解除綁定
                                        </Button>
                                    )}
                                </div>
                            </div>
                        );
                    })}
                </div>
            )}

            <Dialog open={!!confirming} onOpenChange={(o) => !o && setConfirming(null)}>
                <DialogContent className="max-w-md">
                    <DialogHeader>
                        <DialogTitle>解除綁定「{confirming?.channelName}」？</DialogTitle>
                    </DialogHeader>
                    <p className="text-sm text-muted-foreground">
                        會刪掉這個後台裡的帳號資料、圖文選單紀錄和排程。LINE 上的圖文選單不會被刪，官方帳號本身也不受影響。
                    </p>
                    <div className="flex justify-end gap-2 pt-2">
                        <Button variant="outline" onClick={() => setConfirming(null)}>
                            取消
                        </Button>
                        <Button
                            variant="destructive"
                            disabled={remove.isPending}
                            onClick={() =>
                                confirming &&
                                remove.mutate(confirming.id, {
                                    onSuccess: () => {
                                        toast.success('已解除綁定');
                                        setConfirming(null);
                                    },
                                })
                            }
                        >
                            解除綁定
                        </Button>
                    </div>
                </DialogContent>
            </Dialog>
        </div>
    );
}
