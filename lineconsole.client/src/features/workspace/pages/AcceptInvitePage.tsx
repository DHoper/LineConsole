import { useQuery } from '@tanstack/react-query';
import { Loader2, Users } from 'lucide-react';
import { useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router-dom';
import { toast } from 'sonner';

import { Button } from '@/components/ui/button';
import AuthCard from '@/features/auth/components/AuthCard';
import { useAuth } from '@/features/auth/stores/useAuth';
import { roleNames } from '@/features/auth/types';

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
                <div className="flex justify-center py-6">
                    <Loader2 className="w-8 h-8 animate-spin text-muted-foreground" />
                </div>
            </AuthCard>
        );
    }

    if (isError || !preview) {
        return (
            <AuthCard title="團隊邀請">
                <p className="text-sm text-center">邀請連結無效。請確認連結有沒有複製完整，或請對方重新邀請。</p>
                <Button asChild variant="outline" className="w-full">
                    <Link to="/">回首頁</Link>
                </Button>
            </AuthCard>
        );
    }

    const here = `/invite/${token}`;
    const emailMatches = user && user.email.toLowerCase() === preview.email.toLowerCase();

    return (
        <AuthCard title="團隊邀請">
            <div className="flex flex-col items-center text-center gap-2">
                <Users className="w-12 h-12 text-primary" />
                <p className="text-sm">
                    你受邀以「<span className="font-medium">{roleNames[preview.role]}</span>」的身分加入
                </p>
                <p className="text-lg font-semibold">{preview.workspaceName}</p>
                <p className="text-xs text-muted-foreground">邀請寄給 {preview.email}</p>
            </div>

            {preview.status !== 'pending' ? (
                <p className="rounded-md border border-destructive/30 bg-destructive/5 p-3 text-sm text-destructive text-center">
                    這個邀請{statusText[preview.status]}，請對方重新邀請。
                </p>
            ) : emailMatches ? (
                <Button className="w-full" onClick={accept} disabled={accepting}>
                    {accepting ? '加入中...' : '接受邀請'}
                </Button>
            ) : user ? (
                <div className="space-y-2 text-sm text-center">
                    <p>
                        你現在登入的是 {user.email}，跟邀請的 Email 不一樣。請先登出，再用 {preview.email} 登入。
                    </p>
                    <Button variant="outline" className="w-full" onClick={async () => {
                        await logout();
                        navigate(`/auth/login?next=${encodeURIComponent(here)}`);
                    }}>
                        登出並換帳號
                    </Button>
                </div>
            ) : preview.hasAccount ? (
                <Button asChild className="w-full">
                    <Link to={`/auth/login?next=${encodeURIComponent(here)}`}>登入後接受邀請</Link>
                </Button>
            ) : (
                <Button asChild className="w-full">
                    <Link to={`/auth/register?invite=${encodeURIComponent(token)}`}>建立帳號並加入</Link>
                </Button>
            )}
        </AuthCard>
    );
}
