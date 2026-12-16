import { Alert, Button, Input, Space, Typography } from 'antd';
import { Copy } from 'lucide-react';

import { toast } from '@/libs/ui/toast';

/**
 * 邀請建立後顯示的連結：可以複製起來用 LINE 傳給對方。
 * 連結只會出現這一次（系統只存加密過的版本），關掉就看不到了，要的話重新邀請一次。
 */
export default function InviteLinkResult({ email, link, emailSent }: { email: string; link: string; emailSent?: boolean | null }) {
    const copy = async () => {
        try {
            await navigator.clipboard.writeText(link);
            toast.success('已複製連結');
        } catch {
            toast.warning('沒辦法自動複製，請手動選取連結複製');
        }
    };
    return (
        <div className="space-y-3">
            {emailSent ? (
                <Alert type="success" showIcon title={`邀請信已寄給 ${email}`} />
            ) : (
                <Alert
                    type="warning"
                    showIcon
                    title={`邀請已建立，但信沒有寄到 ${email}`}
                    description="目前寄信功能還在試用階段，只能寄給少數信箱。請複製下面的連結，用 LINE 或其他方式傳給對方。"
                />
            )}
            <div>
                <Typography.Text type="secondary" className="text-sm">
                    也可以直接把這條連結傳給對方（只會顯示這一次）：
                </Typography.Text>
                <Space.Compact className="mt-1 w-full">
                    <Input readOnly value={link} aria-label="邀請連結" onFocus={(e) => e.target.select()} />
                    <Button type="primary" icon={<Copy size={14} />} onClick={copy}>
                        複製
                    </Button>
                </Space.Compact>
            </div>
        </div>
    );
}
