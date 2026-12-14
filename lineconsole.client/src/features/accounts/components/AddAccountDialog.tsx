import { Alert, Form, Input, Modal, Typography } from 'antd';
import { cloneElement, isValidElement, useState } from 'react';

import { useSystemInfo } from '@/features/system/api/systemAPI';
import { toast } from '@/libs/ui/toast';

import { useCreateAccount } from '../api/accountsAPI';
import { useCurrentAccountStore } from '../stores/currentAccount';

const EMPTY = { channelName: '', channelId: '', channelSecret: '', channelAccessToken: '' };

/** 新增官方帳號：送出後後端會先拿 token 問 LINE，LINE 接受才存（加密存放） */
export default function AddAccountDialog({ trigger }: { trigger: React.ReactNode }) {
    const [open, setOpen] = useState(false);
    const [form, setForm] = useState(EMPTY);
    const create = useCreateAccount();
    const setAccountId = useCurrentAccountStore((s) => s.setAccountId);
    const { data: system } = useSystemInfo();
    const demo = system?.mode === 'Demo';

    const set = (key: keyof typeof EMPTY) => (e: React.ChangeEvent<HTMLInputElement | HTMLTextAreaElement>) =>
        setForm((f) => ({ ...f, [key]: e.target.value }));

    const submit = () => {
        if (!form.channelId.trim() || !form.channelSecret.trim() || !form.channelAccessToken.trim()) {
            toast.warning('Channel ID、Channel Secret、Access Token 都要填');
            return;
        }
        create.mutate(
            { ...form, channelName: form.channelName.trim() || undefined },
            {
                onSuccess: (res) => {
                    if (res.data) {
                        setAccountId(res.data.id);
                        toast.success(
                            res.data.webhookStatus === 'Configured'
                                ? `已綁定「${res.data.channelName}」，Webhook 也設定好了`
                                : `已綁定「${res.data.channelName}」`,
                        );
                    }
                    setForm(EMPTY);
                    setOpen(false);
                },
            },
        );
    };

    const openTrigger = isValidElement<{ onClick?: () => void }>(trigger)
        ? cloneElement(trigger, { onClick: () => setOpen(true) })
        : <span onClick={() => setOpen(true)}>{trigger}</span>;

    return (
        <>
            {openTrigger}
            <Modal
                open={open}
                title="新增 LINE 官方帳號"
                width={{ xs: '100%', md: 560 }}
                onCancel={() => setOpen(false)}
                cancelText="取消"
                cancelButtonProps={{ disabled: create.isPending }}
                okText={create.isPending ? '向 LINE 驗證中...' : '驗證並綁定'}
                okButtonProps={{ disabled: create.isPending }}
                onOk={submit}
                destroyOnHidden
            >
                <div className="flex flex-col gap-4">
                    <Typography.Paragraph type="secondary" className="!mb-0">
                        先在 LINE 官方帳號後台（LINE Official Account Manager）→「設定」→「Messaging API」按「啟用」，再到{' '}
                        <a href="https://developers.line.biz/console/" target="_blank" rel="noreferrer" className="underline">
                            LINE Developers
                        </a>{' '}
                        複製下面三個值。送出後會向 LINE 驗證，再自動設定 Webhook、檢查是不是認證帳號、匯入現有好友。憑證加密存放，之後不會再顯示。
                    </Typography.Paragraph>
                    {demo && (
                        <Alert
                            type="info"
                            showIcon
                            title="展示模式：LINE 是模擬的，Channel ID 填任意數字、其他欄位隨便填就能綁定；Access Token 用 invalid 開頭，可以看 LINE 拒絕時的樣子。"
                        />
                    )}

                    <Form
                        layout="vertical"
                        component="div"
                        requiredMark={false}
                        className="[&_.ant-form-item]:!mb-3"
                    >
                        <Form.Item label="顯示名稱（選填，不填就用 LINE 上的名稱）" htmlFor="channelName">
                            <Input id="channelName" value={form.channelName} onChange={set('channelName')} />
                        </Form.Item>
                        <Form.Item label="Channel ID" htmlFor="channelId" help="在 Basic settings 頁面">
                            <Input id="channelId" inputMode="numeric" placeholder="例如 2001234567" value={form.channelId} onChange={set('channelId')} />
                        </Form.Item>
                        <Form.Item label="Channel Secret" htmlFor="channelSecret" help="也在 Basic settings 頁面">
                            <Input.Password id="channelSecret" value={form.channelSecret} onChange={set('channelSecret')} />
                        </Form.Item>
                        <Form.Item label="Channel Access Token（長期）" htmlFor="channelAccessToken" help="在 Messaging API 頁面最下面，沒有就按 Issue 產生">
                            <Input.TextArea id="channelAccessToken" rows={3} value={form.channelAccessToken} onChange={set('channelAccessToken')} />
                        </Form.Item>
                    </Form>
                </div>
            </Modal>
        </>
    );
}
