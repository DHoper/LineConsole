import { Button, Form, Input } from 'antd';
import { MailCheck } from 'lucide-react';
import { useState } from 'react';
import { Link } from 'react-router-dom';

import { authAPI } from '@/features/auth/api/authAPI';
import { toast } from '@/libs/ui/toast';

import AuthCard, { AuthResult, DemoOutboxLink } from '../components/AuthCard';

/** 忘記密碼：寄重設連結到信箱（不管 Email 有沒有註冊，畫面都一樣，不透露誰有帳號） */
export default function ForgotPasswordPage() {
    const [email, setEmail] = useState('');
    const [sent, setSent] = useState(false);
    const [loading, setLoading] = useState(false);

    const submit = async () => {
        if (!email.trim()) {
            toast.warning('請輸入 Email');
            return;
        }
        setLoading(true);
        try {
            await authAPI.forgotPassword(email.trim());
            setSent(true);
        } catch {
            // 錯誤訊息由 HTTP 客戶端顯示
        } finally {
            setLoading(false);
        }
    };

    return (
        <AuthCard title="忘記密碼" subtitle={sent ? undefined : '輸入註冊的 Email，我們會寄重設密碼的連結給你'}>
            {sent ? (
                <AuthResult icon={<MailCheck size={56} strokeWidth={1.5} className="text-primary" />}>
                    <p className="text-sm">
                        如果 <span className="font-medium">{email}</span> 有註冊，幾分鐘內會收到重設密碼的信。連結 24 小時內有效。
                    </p>
                    <DemoOutboxLink email={email} />
                    <Link to="/auth/login" className="text-sm">
                        回到登入
                    </Link>
                </AuthResult>
            ) : (
                <Form layout="vertical" onFinish={submit} disabled={loading} requiredMark={false}>
                    <Form.Item label="Email" htmlFor="email">
                        <Input id="email" type="email" size="large" autoComplete="email" placeholder="you@example.com" value={email} onChange={(e) => setEmail(e.target.value)} />
                    </Form.Item>
                    <Button type="primary" htmlType="submit" size="large" block loading={loading}>
                        {loading ? '寄送中...' : '寄重設連結'}
                    </Button>
                    <p className="mt-5 text-sm text-center">
                        <Link to="/auth/login">想起來了，回到登入</Link>
                    </p>
                </Form>
            )}
        </AuthCard>
    );
}
