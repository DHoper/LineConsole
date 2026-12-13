import { useQuery } from '@tanstack/react-query';
import { Spin, Typography } from 'antd';
import { CheckCircle2, XCircle } from 'lucide-react';
import { useSearchParams } from 'react-router-dom';

import { authAPI } from '@/features/auth/api/authAPI';
import { errorMessageOf } from '@/libs/http/axiosClient';

import AuthCard, { AuthResult, LinkButton } from '../components/AuthCard';

/** 驗證信裡的連結打開這頁：/verify-email?userId=...&token=... */
export default function VerifyEmailPage() {
    const [params] = useSearchParams();
    const userId = params.get('userId') ?? '';
    const token = params.get('token') ?? '';

    const { isLoading, isError, error } = useQuery({
        queryKey: ['verify-email', userId, token],
        queryFn: () => authAPI.confirmEmail(userId, token),
        enabled: !!userId && !!token,
        retry: false,
        staleTime: Infinity,
    });

    return (
        <AuthCard title="驗證 Email">
            {isLoading ? (
                <div className="flex justify-center py-8">
                    <Spin size="large" />
                </div>
            ) : isError || !userId || !token ? (
                <AuthResult icon={<XCircle size={56} strokeWidth={1.5} className="text-red-500" />}>
                    <p className="text-sm">{errorMessageOf(error) ?? '驗證連結不完整，請從信裡重新點一次。'}</p>
                    <Typography.Text type="secondary" className="text-xs">
                        連結 24 小時內有效。過期的話，登入頁可以重寄驗證信。
                    </Typography.Text>
                    <LinkButton size="large" to="/auth/login">
                        回到登入
                    </LinkButton>
                </AuthResult>
            ) : (
                <AuthResult icon={<CheckCircle2 size={56} strokeWidth={1.5} className="text-primary" />}>
                    <p className="text-sm">Email 驗證完成，可以登入了。</p>
                    <LinkButton type="primary" size="large" to="/auth/login">
                        前往登入
                    </LinkButton>
                </AuthResult>
            )}
        </AuthCard>
    );
}
