import { Loader2 } from 'lucide-react';
import { Navigate, Outlet, useLocation } from 'react-router-dom';

import { useAuth } from '@/features/auth/stores/useAuth';

/**
 * 路由守衛：先問後端「我是誰」（登入憑證在 httpOnly Cookie），沒登入就去登入頁，登入後回到原本的頁面。
 */
export default function RequireAuth() {
    const { user, isLoading } = useAuth();
    const location = useLocation();

    if (isLoading) {
        return (
            <div className="flex h-screen justify-center items-center text-gray-500">
                <Loader2 className="w-6 h-6 animate-spin" />
            </div>
        );
    }
    if (!user) {
        const next = encodeURIComponent(location.pathname + location.search);
        return <Navigate to={`/auth/login?next=${next}`} replace />;
    }
    return <Outlet />;
}
