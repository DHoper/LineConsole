import { useQuery } from '@tanstack/react-query';

import { ApiResponse } from '@/features/common/types/api';
import { axiosClient } from '@/libs/http/axiosClient';

export interface SystemInfo {
    mode: 'Demo' | 'Live';
    /** 程式版本（git commit），本機開發是 dev */
    version: string;
    /** 展示模式才有：公開的展示帳號 */
    demoAccount: { email: string; password: string } | null;
    /** 信不會真的寄出（展示、開發）：顯示「寄出的信」的連結 */
    emailOutbox: boolean;
    /** 只開放收到開店邀請的人註冊（內部測試期間） */
    inviteOnly: boolean;
}

export const systemAPI = {
    info: async (): Promise<ApiResponse<SystemInfo>> => {
        const res = await axiosClient.get('/system/info');
        return res.data;
    },
};

/** 系統資訊（執行模式）：整個程式執行期間不會變，只抓一次 */
export const useSystemInfo = () =>
    useQuery({
        queryKey: ['system-info'],
        queryFn: systemAPI.info,
        select: (res) => res.data,
        staleTime: Infinity,
    });
