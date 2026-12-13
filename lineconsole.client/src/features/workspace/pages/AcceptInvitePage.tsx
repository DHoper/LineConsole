import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Spin, Tag, Typography } from 'antd';
import { Users } from 'lucide-react';
import { useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';

import AuthCard, { LinkButton } from '@/features/auth/components/AuthCard';
import { useAuth } from '@/features/auth/stores/useAuth';
import { roleNames } from '@/features/auth/types';
import { toast } from '@/libs/ui/toast';

import { workspaceAPI } from '../api/workspaceAPI';

const statusText = { accepted: '已經用過了', revoked: '已經被取消', expired: '已經過期' } as const;

/**
 * 邀請信的連結：/invite/邀請碼。
 * 已登入而且 Email 對：按一下就加入；還沒登入：有帳號去登入、沒帳號去註冊（都會回到這裡或直接加入）。
 */
export default function AcceptInvitePage() {
    const { token = '' } = useParams();
    const navigate = useNavigate();
    const { user, isLoading: meLoading, refresh, switchWorkspace, logout } = useAuth();
    const [accepting, setAccepting] = useState(false);

    const { data: preview, isLoading, isError } = useQuery({
        queryKey: ['invitation', token],
        queryFn: () => workspaceAPI.previewInvitation(token),
        select: (r) => r.data,
        retry: false,
    });

    const accept = async () => {
        setAccepting(true);
        try {
            const res = await workspaceAPI.acceptInvitation(token);
            if (res.data) {
                await refresh();
                switchWorkspace(res.data.workspaceId);
                toast.success(`已加入「${res.data.workspaceName}」`);
                navigate('/dashboard', { replace: true });
            }
        } catch {
            // 錯誤訊息由 HTTP 客戶端顯示
        } finally {
            setAccepting(false);
        }
    };

    if (isLoading || meLoading) {
        return (
            <AuthCard title="團隊邀請">
                <div className="flex justify-center py-8">
                    <Spin size="large" />
                </div>
            </AuthCard>
        );
    }

    if (isError || !preview) {
        return (
            <AuthCard title="團隊邀請">
                <Alert type="error" showIcon title="邀請連結無效。請確認連結有沒有複製完整，或請對方重新邀請。" />
                <LinkButton to="/" block size="large">
                    回首頁
                </LinkButton>
            </AuthCard>
        );
    }

    const here = `/invite/${token}`;
    const emailMatches = user && user.email.toLowerCase() === preview.email.toLowerCase();

    return (
        <AuthCard title="團隊邀請">
            <div className="flex flex-col items-center gap-2 rounded-xl bg-[#f0faf4] px-4 py-6 text-center">
                <span className="mb-1 inline-flex h-14 w-14 items-center justify-center rounded-full bg-white text-primary shadow-sm">
                    <Users size={28} />
                </span>
                <p className="text-sm">
                    你受邀以「<span className="font-medium">{roleNames[preview.role]}</span>」的身分加入
                </p>
                <p className="text-xl font-semibold break-words">{preview.workspaceName}</p>
                <Tag className="m-0 max-w-full truncate">邀請寄給 {preview.email}</Tag>
            </div>

            {preview.status !== 'pending' ? (
                <Alert type="error" showIcon title={`這個邀請${statusText[preview.status]}，請對方重新邀請。`} />
            ) : emailMatches ? (
                <Button type="primary" size="large" block onClick={accept} loading={accepting}>
                    {accepting ? '加入中...' : '接受邀請'}
                </Button>
            ) : user ? (
                <div className="space-y-3">
                    <Alert type="warning" showIcon title={`你現在登入的是 ${user.email}，跟邀請的 Email 不一樣。請先登出，再用 ${preview.email} 登入。`} />
                    <Button
                        size="large"
                        block
                        onClick={async () => {
                            await logout();
                            navigate(`/auth/login?next=${encodeURIComponent(here)}`);
                        }}
                    >
                        登出並換帳號
                    </Button>
                </div>
            ) : preview.hasAccount ? (
                <LinkButton type="primary" size="large" block to={`/auth/login?next=${encodeURIComponent(here)}`}>
                    登入後接受邀請
                </LinkButton>
            ) : (
                <LinkButton type="primary" size="large" block to={`/auth/register?invite=${encodeURIComponent(token)}`}>
                    建立帳號並加入
                </LinkButton>
            )}
            {preview.status === 'pending' && (
                <Typography.Paragraph type="secondary" className="text-center text-xs" style={{ margin: 0 }}>
                    加入後就能和團隊一起管理這個店家的 LINE 官方帳號。
                </Typography.Paragraph>
            )}
        </AuthCard>
    );
}
