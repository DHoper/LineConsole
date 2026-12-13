import { yupResolver } from '@hookform/resolvers/yup';
import { CheckCircle2 } from 'lucide-react';
import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { Link, useSearchParams } from 'react-router-dom';
import * as yup from 'yup';

import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { authAPI } from '@/features/auth/api/authAPI';

import AuthCard from '../components/AuthCard';
import { passwordRule } from '../utils';

const schema = yup.object({
    password: passwordRule,
    confirmPassword: yup.string().oneOf([yup.ref('password')], '兩次輸入的密碼不一樣').required('請再輸入一次密碼'),
});

/** 重設密碼信裡的連結打開這頁：/reset-password?userId=...&token=...。成功後所有裝置都要用新密碼重新登入 */
export default function ResetPasswordPage() {
    const [params] = useSearchParams();
    const userId = params.get('userId') ?? '';
    const token = params.get('token') ?? '';
    const [done, setDone] = useState(false);
    const { register, handleSubmit, formState: { errors, isSubmitting } } = useForm({ resolver: yupResolver(schema), mode: 'onTouched' });

    const onSubmit = async (form: { password: string }) => {
        try {
            await authAPI.resetPassword(userId, token, form.password);
            setDone(true);
        } catch {
            // 錯誤訊息由 HTTP 客戶端顯示（例如連結過期）
        }
    };

    if (done) {
        return (
            <AuthCard title="密碼已重設">
                <div className="flex flex-col items-center text-center gap-3">
                    <CheckCircle2 className="w-12 h-12 text-primary" />
                    <p className="text-sm">之前登入的裝置都已經登出，請用新密碼登入。</p>
                    <Button asChild>
                        <Link to="/auth/login">前往登入</Link>
                    </Button>
                </div>
            </AuthCard>
        );
    }

    return (
        <AuthCard title="設定新密碼">
            {!userId || !token ? (
                <p className="text-sm text-destructive">連結不完整，請從信裡重新點一次，或重新申請。</p>
            ) : (
                <form onSubmit={handleSubmit(onSubmit)} className="space-y-3">
                    <div className="space-y-1.5">
                        <Label htmlFor="password">新密碼（至少 8 個字元，要有數字）</Label>
                        <Input id="password" type="password" autoComplete="new-password" {...register('password')} disabled={isSubmitting} />
                        <p className="text-xs text-destructive min-h-[16px]">{errors.password?.message ?? ' '}</p>
                    </div>
                    <div className="space-y-1.5">
                        <Label htmlFor="confirmPassword">再輸入一次</Label>
                        <Input id="confirmPassword" type="password" autoComplete="new-password" {...register('confirmPassword')} disabled={isSubmitting} />
                        <p className="text-xs text-destructive min-h-[16px]">{errors.confirmPassword?.message ?? ' '}</p>
                    </div>
                    <Button type="submit" className="w-full" disabled={isSubmitting}>
                        {isSubmitting ? '設定中...' : '設定新密碼'}
                    </Button>
                </form>
            )}
            <p className="text-sm text-center">
                <Link to="/auth/forgot-password" className="text-primary underline">
                    重新申請重設連結
                </Link>
            </p>
        </AuthCard>
    );
}
