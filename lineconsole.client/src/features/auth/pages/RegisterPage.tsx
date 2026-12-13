import { yupResolver } from '@hookform/resolvers/yup';
import { useQuery } from '@tanstack/react-query';
import { MailCheck } from 'lucide-react';
import { useEffect, useState } from 'react';
import { useForm } from 'react-hook-form';
import { Link, useNavigate, useSearchParams } from 'react-router-dom';
import { toast } from 'sonner';
import * as yup from 'yup';

import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { Label } from '@/components/ui/label';
import { authAPI } from '@/features/auth/api/authAPI';
import { useAuth } from '@/features/auth/stores/useAuth';
import { roleNames } from '@/features/auth/types';
import { workspaceAPI } from '@/features/workspace/api/workspaceAPI';

import AuthCard, { DemoOutboxLink } from '../components/AuthCard';
import { passwordRule, safeNext } from '../utils';

interface RegisterFormData {
    displayName: string;
    email: string;
    workspaceName?: string;
    password: string;
    confirmPassword: string;
}

const schema: yup.ObjectSchema<RegisterFormData> = yup.object({
    displayName: yup.string().max(50, '最多 50 個字').required('請輸入你的名字'),
    email: yup.string().email('Email 格式不正確').required('請輸入 Email'),
    workspaceName: yup.string().max(100, '最多 100 個字').optional(),
    password: passwordRule,
    confirmPassword: yup.string().oneOf([yup.ref('password')], '兩次輸入的密碼不一樣').required('請再輸入一次密碼'),
});

/**
 * 註冊：建立帳號＋自己的店家（工作區）。從邀請連結來的（?invite=邀請碼）改成加入對方的店家，Email 固定是被邀請的那個。
 * LINE 官方帳號登入後再綁定。
 */
export default function RegisterPage() {
    const navigate = useNavigate();
    const [params] = useSearchParams();
    const invite = params.get('invite');
    const { signedIn } = useAuth();
    const [sentTo, setSentTo] = useState<string | null>(null);

    const { data: preview } = useQuery({
        queryKey: ['invitation', invite],
        queryFn: () => workspaceAPI.previewInvitation(invite!),
        select: (r) => r.data,
        enabled: !!invite,
        retry: false,
    });

    const {
        register,
        handleSubmit,
        setValue,
        formState: { errors, isSubmitting },
    } = useForm<RegisterFormData>({ resolver: yupResolver(schema), mode: 'onTouched' });

    useEffect(() => {
        if (preview?.email) setValue('email', preview.email);
    }, [preview, setValue]);

    const onSubmit = async (form: RegisterFormData) => {
        try {
            const res = await authAPI.register({
                email: form.email,
                password: form.password,
                displayName: form.displayName,
                workspaceName: invite ? undefined : form.workspaceName?.trim() || undefined,
                invitationToken: invite ?? undefined,
            });
            if (!res.data) return;
            if (res.data.emailConfirmationRequired) {
                setSentTo(form.email);
                return;
            }
            // 不用驗證 Email（展示模式、從邀請連結註冊）：直接登入
            const login = await authAPI.login({ email: form.email, password: form.password });
            if (login.data) {
                signedIn(login.data.user);
                toast.success(invite ? `已加入「${preview?.workspaceName ?? '店家'}」` : '註冊完成，接著綁定你的 LINE 官方帳號');
                navigate(invite ? '/dashboard' : safeNext(params.get('next') ?? '/accounts'), { replace: true });
            }
        } catch {
            // 錯誤訊息由 HTTP 客戶端統一顯示
        }
    };

    if (sentTo) {
        return (
            <AuthCard title="請到信箱收驗證信">
                <div className="flex flex-col items-center text-center gap-3">
                    <MailCheck className="w-12 h-12 text-primary" />
                    <p className="text-sm">
                        我們寄了一封信到 <span className="font-medium">{sentTo}</span>，點信裡的「驗證 Email」就完成註冊。
                    </p>
                    <p className="text-xs text-muted-foreground">沒收到？看一下垃圾郵件匣，或按下面重寄。</p>
                    <Button variant="outline" size="sm" onClick={async () => {
                        await authAPI.resendConfirmation(sentTo);
                        toast.success('已重寄驗證信');
                    }}>
                        重寄驗證信
                    </Button>
                    <DemoOutboxLink email={sentTo} />
                    <Link to="/auth/login" className="text-sm text-primary underline">
                        回到登入
                    </Link>
                </div>
            </AuthCard>
        );
    }

    const field = (name: keyof RegisterFormData, label: string, type = 'text', extra?: React.InputHTMLAttributes<HTMLInputElement>) => (
        <div className="space-y-1.5">
            <Label htmlFor={name}>{label}</Label>
            <Input id={name} type={type} {...register(name)} disabled={isSubmitting} {...extra} />
            <p className="text-xs text-destructive min-h-[16px]">{errors[name]?.message ?? ' '}</p>
        </div>
    );

    return (
        <AuthCard
            title={invite ? '加入團隊' : '免費註冊'}
            subtitle={invite ? undefined : '建立帳號後就能綁定 LINE 官方帳號'}
        >
            {invite && preview && preview.status === 'pending' && (
                <div className="rounded-md border border-primary/30 bg-primary/5 p-3 text-sm">
                    你受邀以「{roleNames[preview.role]}」的身分加入「<span className="font-medium">{preview.workspaceName}</span>」。
                    {preview.hasAccount && (
                        <>
                            {' '}這個 Email 已經有帳號了，
                            <Link to={`/auth/login?next=${encodeURIComponent(`/invite/${invite}`)}`} className="text-primary underline">
                                直接登入接受邀請
                            </Link>
                            。
                        </>
                    )}
                </div>
            )}
            {invite && preview && preview.status !== 'pending' && (
                <p className="rounded-md border border-destructive/30 bg-destructive/5 p-3 text-sm text-destructive">
                    這個邀請連結已經{preview.status === 'expired' ? '過期' : preview.status === 'revoked' ? '被取消' : '用過'}了，請對方重新邀請。
                </p>
            )}

            <form onSubmit={handleSubmit(onSubmit)} className="space-y-1">
                {field('displayName', '你的名字', 'text', { autoComplete: 'name' })}
                {field('email', 'Email', 'email', { autoComplete: 'email', readOnly: !!preview?.email })}
                {!invite && field('workspaceName', '店家名稱（選填，之後可以改）', 'text', { placeholder: '例如：小美咖啡' })}
                {field('password', '密碼（至少 8 個字元，要有數字）', 'password', { autoComplete: 'new-password' })}
                {field('confirmPassword', '再輸入一次密碼', 'password', { autoComplete: 'new-password' })}

                <Button type="submit" className="w-full" disabled={isSubmitting}>
                    {isSubmitting ? '建立中...' : invite ? '建立帳號並加入' : '建立帳號'}
                </Button>
            </form>

            <p className="text-sm text-center text-muted-foreground">
                已經有帳號？{' '}
                <Link to="/auth/login" className="text-primary underline">
                    登入
                </Link>
            </p>
        </AuthCard>
    );
}
