import { yupResolver } from '@hookform/resolvers/yup';
import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Divider, Form, Input, Typography } from 'antd';
import { MailCheck } from 'lucide-react';
import { useEffect, useState } from 'react';
import { Controller, useForm } from 'react-hook-form';
import { Link, useNavigate, useSearchParams } from 'react-router-dom';
import * as yup from 'yup';

import { authAPI } from '@/features/auth/api/authAPI';
import { useAuth } from '@/features/auth/stores/useAuth';
import { roleNames } from '@/features/auth/types';
import { workspaceAPI } from '@/features/workspace/api/workspaceAPI';
import { toast } from '@/libs/ui/toast';

import AuthCard, { AuthResult, DemoOutboxLink } from '../components/AuthCard';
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
        control,
        handleSubmit,
        setValue,
        formState: { errors, isSubmitting },
    } = useForm<RegisterFormData>({
        resolver: yupResolver(schema),
        mode: 'onTouched',
        defaultValues: { displayName: '', email: '', workspaceName: '', password: '', confirmPassword: '' },
    });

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
                <AuthResult icon={<MailCheck size={56} strokeWidth={1.5} className="text-primary" />}>
                    <p className="text-sm">
                        我們寄了一封信到 <span className="font-medium">{sentTo}</span>，點信裡的「驗證 Email」就完成註冊。
                    </p>
                    <Typography.Text type="secondary" className="text-xs">
                        沒收到？看一下垃圾郵件匣，或按下面重寄。
                    </Typography.Text>
                    <Button
                        onClick={async () => {
                            await authAPI.resendConfirmation(sentTo);
                            toast.success('已重寄驗證信');
                        }}
                    >
                        重寄驗證信
                    </Button>
                    <DemoOutboxLink email={sentTo} />
                    <Link to="/auth/login" className="text-sm">
                        回到登入
                    </Link>
                </AuthResult>
            </AuthCard>
        );
    }

    const field = (name: keyof RegisterFormData, label: string, type = 'text', extra?: { autoComplete?: string; placeholder?: string; readOnly?: boolean }) => (
        <Form.Item label={label} htmlFor={name} validateStatus={errors[name] ? 'error' : undefined} help={errors[name]?.message}>
            <Controller
                name={name}
                control={control}
                render={({ field: f }) => {
                    const props = { ...f, value: f.value ?? '', id: name, size: 'large' as const, ...extra };
                    return type === 'password' ? <Input.Password {...props} /> : <Input type={type} {...props} />;
                }}
            />
        </Form.Item>
    );

    return (
        <AuthCard title={invite ? '加入團隊' : '免費註冊'} subtitle={invite ? undefined : '建立帳號後就能綁定 LINE 官方帳號'}>
            {invite && preview && preview.status === 'pending' && (
                <Alert
                    type="success"
                    showIcon
                    title={
                        <span>
                            你受邀以「{roleNames[preview.role]}」的身分加入「<span className="font-medium">{preview.workspaceName}</span>」。
                            {preview.hasAccount && (
                                <>
                                    {' '}這個 Email 已經有帳號了，
                                    <Link to={`/auth/login?next=${encodeURIComponent(`/invite/${invite}`)}`} className="underline">
                                        直接登入接受邀請
                                    </Link>
                                    。
                                </>
                            )}
                        </span>
                    }
                />
            )}
            {invite && preview && preview.status !== 'pending' && (
                <Alert
                    type="error"
                    showIcon
                    title={`這個邀請連結已經${preview.status === 'expired' ? '過期' : preview.status === 'revoked' ? '被取消' : '用過'}了，請對方重新邀請。`}
                />
            )}

            <Form layout="vertical" component="form" onFinish={() => handleSubmit(onSubmit)()} disabled={isSubmitting} requiredMark={false}>
                {field('displayName', '你的名字', 'text', { autoComplete: 'name' })}
                {field('email', 'Email', 'email', { autoComplete: 'email', readOnly: !!preview?.email })}
                {!invite && field('workspaceName', '店家名稱（選填，之後可以改）', 'text', { placeholder: '例如：小美咖啡' })}
                {field('password', '密碼（至少 8 個字元，要有數字）', 'password', { autoComplete: 'new-password' })}
                {field('confirmPassword', '再輸入一次密碼', 'password', { autoComplete: 'new-password' })}

                <Button type="primary" htmlType="submit" size="large" block loading={isSubmitting} className="mt-2">
                    {isSubmitting ? '建立中...' : invite ? '建立帳號並加入' : '建立帳號'}
                </Button>
            </Form>

            <Divider plain style={{ margin: 0 }}>
                <Typography.Text type="secondary" className="text-sm">
                    已經有帳號？{' '}
                    <Link to="/auth/login">登入</Link>
                </Typography.Text>
            </Divider>
        </AuthCard>
    );
}
