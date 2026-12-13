import { MailCheck } from 'lucide-react';
import { useState } from 'react';
import { Link } from 'react-router-dom';
import { toast } from 'sonner';

import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { authAPI } from '@/features/auth/api/authAPI';

import AuthCard, { DemoOutboxLink } from '../components/AuthCard';

/** 忘記密碼：寄重設連結到信箱（不管 Email 有沒有註冊，畫面都一樣，不透露誰有帳號） */
export default function ForgotPasswordPage() {
    const [email, setEmail] = useState('');
    const [sent, setSent] = useState(false);
    const [loading, setLoading] = useState(false);

    const submit = async (e: React.FormEvent) => {
        e.preventDefault();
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
                <div className="flex flex-col items-center text-center gap-3">
                    <MailCheck className="w-12 h-12 text-primary" />
                    <p className="text-sm">
                        如果 <span className="font-medium">{email}</span> 有註冊，幾分鐘內會收到重設密碼的信。連結 24 小時內有效。
                    </p>
                    <DemoOutboxLink email={email} />
                    <Link to="/auth/login" className="text-sm text-primary underline">
                        回到登入
                    </Link>
                </div>
            ) : (
                <form onSubmit={submit} className="space-y-4">
                    <div className="space-y-2">
                        <Label htmlFor="email">Email</Label>
                        <Input id="email" type="email" autoComplete="email" value={email} onChange={(e) => setEmail(e.target.value)} disabled={loading} />
                    </div>
                    <Button type="submit" className="w-full" disabled={loading}>
                        {loading ? '寄送中...' : '寄重設連結'}
                    </Button>
                    <p className="text-sm text-center">
                        <Link to="/auth/login" className="text-primary underline">
                            想起來了，回到登入
                        </Link>
                    </p>
                </form>
            )}
        </AuthCard>
    );
}
