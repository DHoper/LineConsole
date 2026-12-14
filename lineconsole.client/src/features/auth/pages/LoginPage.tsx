import { Alert, Button, Divider, Form, Input, Space, Typography } from 'antd';
import { FlaskConical } from 'lucide-react';
import { useState } from 'react';
import { Link, useNavigate, useSearchParams } from 'react-router-dom';

import { authAPI } from '@/features/auth/api/authAPI';
import { useAuth } from '@/features/auth/stores/useAuth';
import { useSystemInfo } from '@/features/system/api/systemAPI';
import { errorCodeOf, errorMessageOf } from '@/libs/http/axiosClient';
import { toast } from '@/libs/ui/toast';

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

    const handleLogin = async () => {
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
                <Alert
                    type="warning"
                    showIcon
                    icon={<FlaskConical size={18} />}
                    title="展示模式：不需要 LINE 帳號，用展示帳號登入即可"
                    description={
                        <div className="space-y-3 pt-1">
                            <div className="font-mono text-xs break-all">
                                {demo.email} ／ {demo.password}
                            </div>
                            <div>
                                <Button
                                    size="small"
                                    htmlType="button"
                                    onClick={() => {
                                        setEmail(demo.email);
                                        setPassword(demo.password);
                                    }}
                                    disabled={loading}
                                >
                                    帶入展示帳號
                                </Button>
                            </div>
                        </div>
                    }
                />
            )}

            {unconfirmed && (
                <Alert
                    type="info"
                    showIcon
                    title="還沒驗證 Email：請到信箱點驗證連結，再回來登入。"
                    description={
                        <Space orientation="vertical" size={8} className="w-full pt-1">
                            <Button size="small" htmlType="button" onClick={resend}>
                                重寄驗證信
                            </Button>
                            <DemoOutboxLink email={email} />
                        </Space>
                    }
                />
            )}

            <Form layout="vertical" onFinish={handleLogin} requiredMark={false} disabled={loading}>
                <Form.Item label="Email" htmlFor="email">
                    <Input
                        id="email"
                        type="email"
                        size="large"
                        autoComplete="email"
                        placeholder="you@example.com"
                        value={email}
                        onChange={(e) => setEmail(e.target.value)}
                    />
                </Form.Item>
                <Form.Item
                    label="密碼"
                    htmlFor="password"
                    extra={
                        <div className="text-right pt-1">
                            <Link to="/auth/forgot-password" className="text-xs">
                                忘記密碼？
                            </Link>
                        </div>
                    }
                >
                    <Input.Password
                        id="password"
                        size="large"
                        autoComplete="current-password"
                        placeholder="請輸入密碼"
                        value={password}
                        onChange={(e) => setPassword(e.target.value)}
                    />
                </Form.Item>
                <Button type="primary" htmlType="submit" size="large" block loading={loading} autoInsertSpace={false}>
                    {loading ? '登入中...' : '登入'}
                </Button>
            </Form>

            <Divider plain style={{ margin: 0 }}>
                <Typography.Text type="secondary" className="text-sm">
                    {system?.inviteOnly ? (
                        '目前內部測試，只開放收到邀請的人註冊'
                    ) : (
                        <>
                            還沒有帳號嗎？{' '}
                            <Link to={`/auth/register${params.get('next') ? `?next=${encodeURIComponent(next)}` : ''}`}>免費註冊</Link>
                        </>
                    )}
                </Typography.Text>
            </Divider>
        </AuthCard>
    );
}
