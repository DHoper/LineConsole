import { yupResolver } from '@hookform/resolvers/yup';
import { Alert, Button, Form, Input } from 'antd';
import { CheckCircle2 } from 'lucide-react';
import { useState } from 'react';
import { Controller, useForm } from 'react-hook-form';
import { Link, useSearchParams } from 'react-router-dom';
import * as yup from 'yup';

import { authAPI } from '@/features/auth/api/authAPI';

import AuthCard, { AuthResult, LinkButton } from '../components/AuthCard';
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
    const {
        control,
        handleSubmit,
        formState: { errors, isSubmitting },
    } = useForm({ resolver: yupResolver(schema), mode: 'onTouched', defaultValues: { password: '', confirmPassword: '' } });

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
                <AuthResult icon={<CheckCircle2 size={56} strokeWidth={1.5} className="text-primary" />}>
                    <p className="text-sm">之前登入的裝置都已經登出，請用新密碼登入。</p>
                    <LinkButton type="primary" size="large" to="/auth/login">
                        前往登入
                    </LinkButton>
                </AuthResult>
            </AuthCard>
        );
    }

    const fields = [
        { name: 'password', label: '新密碼（至少 8 個字元，要有數字）' },
        { name: 'confirmPassword', label: '再輸入一次' },
    ] as const;

    return (
        <AuthCard title="設定新密碼" subtitle={!userId || !token ? undefined : '設定好之後，所有裝置都要用新密碼重新登入'}>
            {!userId || !token ? (
                <Alert type="error" showIcon title="連結不完整，請從信裡重新點一次，或重新申請。" />
            ) : (
                <Form layout="vertical" onFinish={() => handleSubmit(onSubmit)()} disabled={isSubmitting} requiredMark={false}>
                    {fields.map(({ name, label }) => (
                        <Form.Item key={name} label={label} htmlFor={name} validateStatus={errors[name] ? 'error' : undefined} help={errors[name]?.message}>
                            <Controller
                                name={name}
                                control={control}
                                render={({ field }) => <Input.Password {...field} id={name} size="large" autoComplete="new-password" />}
                            />
                        </Form.Item>
                    ))}
                    <Button type="primary" htmlType="submit" size="large" block loading={isSubmitting} className="mt-2">
                        {isSubmitting ? '設定中...' : '設定新密碼'}
                    </Button>
                </Form>
            )}
            <p className="text-sm text-center">
                <Link to="/auth/forgot-password">重新申請重設連結</Link>
            </p>
        </AuthCard>
    );
}
