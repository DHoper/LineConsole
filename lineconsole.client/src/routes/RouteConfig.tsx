import { lazy } from 'react';
import { Navigate, RouteObject } from 'react-router-dom';

import MainLayout from '@/layouts/MainLayout';

import RequireAuth from './RequireAuth';

const AccountsPage = lazy(() => import('@/features/accounts/pages/AccountsPage'));
const DashboardPage = lazy(() => import('@/features/dashboard/pages/DashboardPage'));
const FriendsPage = lazy(() => import('@/features/friends/pages/FriendsPage'));
const TagsPage = lazy(() => import('@/features/tags/pages/TagsPage'));
const SegmentsPage = lazy(() => import('@/features/tags/pages/SegmentsPage'));
const BroadcastsPage = lazy(() => import('@/features/broadcasts/pages/BroadcastsPage'));
const BroadcastPage = lazy(() => import('@/features/broadcasts/pages/BroadcastPage'));
const AutoReplyPage = lazy(() => import('@/features/autoReply/pages/AutoReplyPage'));
const RichMenuList = lazy(() => import('@/features/richMenu/pages/RichMenuListPage'));
const LoginPage = lazy(() => import('@/features/auth/pages/LoginPage'));
const RegisterPage = lazy(() => import('@/features/auth/pages/RegisterPage'));
const VerifyEmailPage = lazy(() => import('@/features/auth/pages/VerifyEmailPage'));
const ForgotPasswordPage = lazy(() => import('@/features/auth/pages/ForgotPasswordPage'));
const ResetPasswordPage = lazy(() => import('@/features/auth/pages/ResetPasswordPage'));
const AccountSettingsPage = lazy(() => import('@/features/auth/pages/AccountSettingsPage'));
const AcceptInvitePage = lazy(() => import('@/features/workspace/pages/AcceptInvitePage'));
const TeamPage = lazy(() => import('@/features/workspace/pages/TeamPage'));
const AuditLogPage = lazy(() => import('@/features/workspace/pages/AuditLogPage'));
const AdminPage = lazy(() => import('@/features/admin/pages/AdminPage'));
const DemoEmailsPage = lazy(() => import('@/features/system/pages/DemoEmailsPage'));

/**
 * 應用程式所有路由（React Router）。
 * 只有已完成的功能有路由；還沒做的功能不放選單、也不做空頁面。
 */
export const routes: RouteObject[] = [
    // 公開路由：登入、註冊、信裡的連結（驗證 Email、重設密碼、邀請）
    { path: '/auth/login', element: <LoginPage /> },
    { path: '/auth/register', element: <RegisterPage /> },
    { path: '/auth/forgot-password', element: <ForgotPasswordPage /> },
    { path: '/verify-email', element: <VerifyEmailPage /> },
    { path: '/reset-password', element: <ResetPasswordPage /> },
    { path: '/invite/:token', element: <AcceptInvitePage /> },
    { path: '/demo/emails', element: <DemoEmailsPage /> },

    // 需要登入
    {
        path: '/',
        element: <RequireAuth />,
        children: [
            {
                element: <MainLayout />,
                children: [
                    { index: true, element: <Navigate to="/dashboard" replace /> },
                    { path: 'dashboard', element: <DashboardPage /> },
                    { path: 'rich-menu', element: <RichMenuList /> },
                    { path: 'friends', element: <FriendsPage /> },
                    { path: 'tags', element: <TagsPage /> },
                    { path: 'segments', element: <SegmentsPage /> },
                    { path: 'broadcasts', element: <BroadcastsPage /> },
                    { path: 'broadcasts/:id', element: <BroadcastPage /> },
                    { path: 'auto-reply', element: <AutoReplyPage /> },
                    { path: 'accounts', element: <AccountsPage /> },
                    { path: 'team', element: <TeamPage /> },
                    { path: 'audit-logs', element: <AuditLogPage /> },
                    { path: 'settings/account', element: <AccountSettingsPage /> },
                    { path: 'admin', element: <AdminPage /> },
                    { path: '*', element: <Navigate to="/dashboard" replace /> },
                ],
            },
        ],
    },
];
