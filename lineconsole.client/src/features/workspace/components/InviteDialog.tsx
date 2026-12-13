import { Alert, Button, Flex, Form, Input, Modal, Select } from 'antd';
import { UserPlus } from 'lucide-react';
import { useState } from 'react';

import { useAuth } from '@/features/auth/stores/useAuth';
import type { WorkspaceRole } from '@/features/auth/types';
import { toast } from '@/libs/ui/toast';

import { useInvite } from '../api/workspaceAPI';

/** 邀請成員：寄一封邀請信，對方 7 天內點連結加入（沒帳號的直接註冊） */
export default function InviteDialog() {
    const [open, setOpen] = useState(false);
    const [email, setEmail] = useState('');
    const [role, setRole] = useState<WorkspaceRole>('Member');
    const invite = useInvite();
    const { role: myRole } = useAuth();

    const submit = () => {
        if (!email.trim()) {
            toast.warning('請輸入 Email');
            return;
        }
        invite.mutate(
            { email: email.trim(), role },
            {
                onSuccess: () => {
                    toast.success(`邀請信已寄給 ${email.trim()}`);
                    setEmail('');
                    setRole('Member');
                    setOpen(false);
                },
            },
        );
    };

    const roleOptions = [
        { value: 'Member', label: '成員：日常操作（圖文選單、好友等）' },
        ...(myRole === 'Owner' ? [{ value: 'Admin', label: '管理員：再加上綁定帳號、管理團隊' }] : []),
    ];

    return (
        <>
            <Button type="primary" icon={<UserPlus size={16} />} onClick={() => setOpen(true)}>
                邀請成員
            </Button>
            <Modal open={open} title="邀請成員" onCancel={() => setOpen(false)} footer={null} destroyOnHidden>
                <Form layout="vertical" onFinish={submit} requiredMark={false} className="pt-2">
                    <Form.Item label="Email" htmlFor="invite-email">
                        <Input id="invite-email" type="email" value={email} onChange={(e) => setEmail(e.target.value)} placeholder="staff@example.com" />
                    </Form.Item>
                    <Form.Item label="角色" htmlFor="invite-role">
                        <Select id="invite-role" value={role} onChange={(v) => setRole(v as WorkspaceRole)} options={roleOptions} />
                    </Form.Item>
                    <Alert type="info" showIcon className="mb-4" title="對方會收到邀請信，7 天內點連結加入；還沒有帳號的人可以直接註冊。" />
                    <Flex justify="end" gap={8} wrap>
                        <Button htmlType="button" onClick={() => setOpen(false)} autoInsertSpace={false}>
                            取消
                        </Button>
                        <Button type="primary" htmlType="submit" loading={invite.isPending}>
                            {invite.isPending ? '寄送中...' : '寄出邀請'}
                        </Button>
                    </Flex>
                </Form>
            </Modal>
        </>
    );
}
