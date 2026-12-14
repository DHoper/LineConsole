import { useQuery } from '@tanstack/react-query';

import { ApiResponse } from '@/features/common/types/api';
import { axiosClient } from '@/libs/http/axiosClient';

import { CurrentUser, LoginInput, LoginResult, RegisterInput, RegisterResult } from '../types';

/** 帳號相關 API */
export const authAPI = {
    /** 開店邀請信的資訊（不用登入）：寄給誰、還能不能用 */
    previewSignup: async (token: string): Promise<ApiResponse<{ email: string; status: 'pending' | 'accepted' | 'revoked' | 'expired' }>> =>
        (await axiosClient.get(`/auth/signup-invitations/${encodeURIComponent(token)}`, { quiet: true })).data,

    register: async (request: RegisterInput): Promise<ApiResponse<RegisterResult>> =>
        (await axiosClient.post('/auth/register', request)).data,

    /** 登入：成功後瀏覽器會收到 httpOnly Cookie。錯誤由呼叫端自己顯示（要分辨「還沒驗證 Email」） */
    login: async (request: LoginInput): Promise<ApiResponse<LoginResult>> =>
        (await axiosClient.post('/auth/login', request, { quiet: true })).data,

    logout: async () => (await axiosClient.post('/auth/logout', {}, { quiet: true })).data,

    /** 目前登入的人；沒登入回 401（不跳訊息、不導頁） */
    me: async (): Promise<ApiResponse<CurrentUser>> => (await axiosClient.get('/auth/me', { quiet: true })).data,

    confirmEmail: async (userId: string, token: string): Promise<ApiResponse<null>> =>
        (await axiosClient.post('/auth/confirm-email', { userId, token }, { quiet: true })).data,

    resendConfirmation: async (email: string): Promise<ApiResponse<null>> =>
        (await axiosClient.post('/auth/resend-confirmation', { email })).data,

    forgotPassword: async (email: string): Promise<ApiResponse<null>> =>
        (await axiosClient.post('/auth/forgot-password', { email })).data,

    resetPassword: async (userId: string, token: string, newPassword: string): Promise<ApiResponse<null>> =>
        (await axiosClient.post('/auth/reset-password', { userId, token, newPassword })).data,

    changePassword: async (currentPassword: string, newPassword: string): Promise<ApiResponse<LoginResult>> =>
        (await axiosClient.post('/auth/change-password', { currentPassword, newPassword })).data,

    signOutEverywhere: async (): Promise<ApiResponse<null>> => (await axiosClient.post('/auth/sign-out-everywhere', {})).data,
};

export const ME_KEY = ['me'];

/** 目前登入的人（null＝沒登入）。打開網頁時問一次後端，Cookie 有效就是登入中 */
export const useMe = () =>
    useQuery({
        queryKey: ME_KEY,
        queryFn: async () => {
            try {
                return (await authAPI.me()).data;
            } catch {
                return null;
            }
        },
        staleTime: 60_000,
        retry: false,
    });
