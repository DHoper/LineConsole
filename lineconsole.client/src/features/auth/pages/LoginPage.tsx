import { useState } from 'react';
import { Link, useNavigate, useSearchParams } from 'react-router-dom';
import { toast } from 'sonner';

import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { authAPI } from '@/features/auth/api/authAPI';
import { useAuth } from '@/features/auth/stores/useAuth';
import { useSystemInfo } from '@/features/system/api/systemAPI';
import { errorCodeOf, errorMessageOf } from '@/libs/http/axiosClient';

import AuthCard, { DemoOutboxLink } from '../components/AuthCard';
import { safeNext } from '../utils';

export default function LoginPage() {
    const navigate = useNavigate();
    const [params] = useSearchParams();
    const next = safeNext(params.get('next'));
    const { signedIn } = useAuth();

    const [email, setEmail] = useState('');
    const [password, setPassword] = useState('');
    const [loading, setLoading] = useState(false);
    const [unconfirmed, setUnconfirmed] = useState(false);
    const { data: system } = useSystemInfo();
    const demo = system?.demoAccount;

    const handleLogin = async (e?: React.FormEvent) => {
        e?.preventDefault();
        if (!email || !password) {
            toast.warning('請填寫 Email 與密碼');
            return;
        }
        setLoading(true);
        setUnconfirmed(false);
        try {
            const res = await authAPI.login({ email, password });
            if (res.data) {
                signedIn(res.data.user);
                toast.success('登入成功');
                navigate(next, { replace: true });
            }
        } catch (err) {
            if (errorCodeOf(err) === 'EMAIL_NOT_CONFIRMED') setUnconfirmed(true);
            else toast.error(errorMessageOf(err) ?? '登入失敗，請稍後再試');
        } finally {
            setLoading(false);
        }
    };

    const resend = async () => {
        await authAPI.resendConfirmation(email);
        toast.success('已重寄驗證信，請到信箱收信');
    };

    return (
        <AuthCard title="登入" subtitle="管理你的 LINE 官方帳號">
            {demo && (
                <div className="rounded-md border border-amber-200 bg-amber-50 p-3 text-sm text-amber-900 space-y-2">
                    <p className="font-medium">展示模式：不需要 LINE 帳號，用展示帳號登入即可</p>
                    <p className="font-mono text-xs">
                        {demo.email} ／ {demo.password}
                    </p>
                    <Button
                        variant="outline"
                        size="sm"
                        type="button"
                        onClick={() => {
                            setEmail(demo.email);
                            setPassword(demo.password);
                        }}
                        disabled={loading}
                    >
                        帶入展示帳號
                    </Button>
                </div>
            )}

            {unconfirmed && (
                <div className="rounded-md border border-blue-200 bg-blue-50 p-3 text-sm text-blue-900 space-y-2">
                    <p>還沒驗證 Email：請到信箱點驗證連結，再回來登入。</p>
                    <Button size="sm" variant="outline" type="button" onClick={resend}>
                        重寄驗證信
                    </Button>
                    <DemoOutboxLink email={email} />
                </div>
            )}

            <form onSubmit={handleLogin} className="space-y-4">
                <div className="space-y-2">
                    <Label htmlFor="email">Email</Label>
                    <Input id="email" type="email" autoComplete="email" placeholder="you@example.com" value={email}
                        onChange={(e) => setEmail(e.target.value)} disabled={loading} />
                </div>
                <div className="space-y-2">
                    <div className="flex items-center justify-between">
                        <Label htmlFor="password">密碼</Label>
                        <Link to="/auth/forgot-password" className="text-xs text-primary underline">
                            忘記密碼？
                        </Link>
                    </div>
                    <Input id="password" type="password" autoComplete="current-password" placeholder="請輸入密碼" value={password}
                        onChange={(e) => setPassword(e.target.value)} disabled={loading} />
                </div>
                <Button type="submit" className="w-full" disabled={loading}>
                    {loading ? '登入中...' : '登入'}
                </Button>
            </form>

            <p className="text-sm text-center text-muted-foreground">
                還沒有帳號嗎？{' '}
                <Link to={`/auth/register${params.get('next') ? `?next=${encodeURIComponent(next)}` : ''}`} className="text-primary underline">
                    免費註冊
                </Link>
            </p>
        </AuthCard>
    );
}
