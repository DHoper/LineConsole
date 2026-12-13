import { useQuery } from '@tanstack/react-query';
import { CheckCircle2, Loader2, XCircle } from 'lucide-react';
import { Link, useSearchParams } from 'react-router-dom';

import { Button } from '@/components/ui/button';
import { authAPI } from '@/features/auth/api/authAPI';
import { errorMessageOf } from '@/libs/http/axiosClient';

import AuthCard from '../components/AuthCard';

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
            <div className="flex flex-col items-center text-center gap-3 py-2">
                {isLoading ? (
                    <Loader2 className="w-10 h-10 animate-spin text-muted-foreground" />
                ) : isError || !userId || !token ? (
                    <>
                        <XCircle className="w-12 h-12 text-destructive" />
                        <p className="text-sm">{errorMessageOf(error) ?? '驗證連結不完整，請從信裡重新點一次。'}</p>
                        <p className="text-xs text-muted-foreground">連結 24 小時內有效。過期的話，登入頁可以重寄驗證信。</p>
                        <Button asChild variant="outline">
                            <Link to="/auth/login">回到登入</Link>
                        </Button>
                    </>
                ) : (
                    <>
                        <CheckCircle2 className="w-12 h-12 text-primary" />
                        <p className="text-sm">Email 驗證完成，可以登入了。</p>
                        <Button asChild>
                            <Link to="/auth/login">前往登入</Link>
                        </Button>
                    </>
                )}
            </div>
        </AuthCard>
    );
}
