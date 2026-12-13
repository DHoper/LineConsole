import { yupResolver } from '@hookform/resolvers/yup';
import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { useNavigate } from 'react-router-dom';
import { toast } from 'sonner';
import * as yup from 'yup';

import { Button } from '@/components/ui/button';
import { Dialog, DialogContent, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { authAPI } from '@/features/auth/api/authAPI';
import { useAuth } from '@/features/auth/stores/useAuth';

import { passwordRule } from '../utils';

const schema = yup.object({
    currentPassword: yup.string().required('請輸入目前的密碼'),
    newPassword: passwordRule,
    confirmPassword: yup.string().oneOf([yup.ref('newPassword')], '兩次輸入的密碼不一樣').required('請再輸入一次新密碼'),
});

/** 個人帳號設定：改密碼、登出所有裝置 */
export default function AccountSettingsPage() {
    const navigate = useNavigate();
    const { user, signedIn, logout } = useAuth();
    const [confirmEverywhere, setConfirmEverywhere] = useState(false);
    const { register, handleSubmit, reset, formState: { errors, isSubmitting } } = useForm({ resolver: yupResolver(schema), mode: 'onTouched' });

    const onSubmit = async (form: { currentPassword: string; newPassword: string }) => {
        try {
            const res = await authAPI.changePassword(form.currentPassword, form.newPassword);
            if (res.data) signedIn(res.data.user);
            reset();
            toast.success('密碼已更新，其他裝置都已登出');
        } catch {
            // 錯誤訊息由 HTTP 客戶端顯示
        }
    };

    const signOutEverywhere = async () => {
        await authAPI.signOutEverywhere();
        await logout();
        toast.success('所有裝置都已登出');
        navigate('/auth/login');
    };

    return (
        <div className="p-6 space-y-6 max-w-2xl mx-auto">
            <div>
                <h1 className="text-2xl font-bold">帳號設定</h1>
                <p className="text-sm text-muted-foreground mt-1">
                    {user?.displayName}・{user?.email}
                </p>
            </div>

            <section className="rounded-lg border bg-white p-6 space-y-4">
                <h2 className="font-semibold">修改密碼</h2>
                <form onSubmit={handleSubmit(onSubmit)} className="space-y-3 max-w-sm">
                    {(['currentPassword', 'newPassword', 'confirmPassword'] as const).map((name) => (
                        <div key={name} className="space-y-1.5">
                            <Label htmlFor={name}>{{ currentPassword: '目前的密碼', newPassword: '新密碼（至少 8 個字元，要有數字）', confirmPassword: '再輸入一次新密碼' }[name]}</Label>
                            <Input id={name} type="password" autoComplete={name === 'currentPassword' ? 'current-password' : 'new-password'} {...register(name)} disabled={isSubmitting} />
                            <p className="text-xs text-destructive min-h-[16px]">{errors[name]?.message ?? ' '}</p>
                        </div>
                    ))}
                    <Button type="submit" disabled={isSubmitting}>
                        {isSubmitting ? '更新中...' : '更新密碼'}
                    </Button>
                </form>
            </section>

            <section className="rounded-lg border bg-white p-6 space-y-3">
                <h2 className="font-semibold">登出所有裝置</h2>
                <p className="text-sm text-muted-foreground">手機或電腦遺失、或在別人的電腦登入忘了登出時使用。所有裝置（包含這台）都要重新登入。</p>
                <Button variant="outline" onClick={() => setConfirmEverywhere(true)}>
                    登出所有裝置
                </Button>
            </section>

            <Dialog open={confirmEverywhere} onOpenChange={setConfirmEverywhere}>
                <DialogContent className="max-w-md">
                    <DialogHeader>
                        <DialogTitle>登出所有裝置？</DialogTitle>
                    </DialogHeader>
                    <p className="text-sm text-muted-foreground">包含現在這台，所有地方都要重新登入。</p>
                    <div className="flex justify-end gap-2">
                        <Button variant="outline" onClick={() => setConfirmEverywhere(false)}>取消</Button>
                        <Button variant="destructive" onClick={signOutEverywhere}>登出所有裝置</Button>
                    </div>
                </DialogContent>
            </Dialog>
        </div>
    );
}
