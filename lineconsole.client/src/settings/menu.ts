import {
    Bot,
    Building2,
    History,
    Home,
    Layout,
    type LucideIcon,
    Send,
    ShieldCheck,
    Tags,
    UserCog,
    Users,
    UsersRound,
} from 'lucide-react';

import type { WorkspaceRole } from '@/features/auth/types';

export interface MenuItem {
    label: string;
    icon: LucideIcon;
    path: string;
    /** 角色至少要這個才顯示 */
    minRole?: WorkspaceRole;
}

/** 已完成的功能 */
export const mainMenu: MenuItem[] = [
    { label: '概覽', path: '/dashboard', icon: Home },
    { label: '圖文選單', path: '/rich-menu', icon: Layout },
    { label: '好友管理', path: '/friends', icon: Users },
    { label: '標籤', path: '/tags', icon: Tags },
    { label: '分眾', path: '/segments', icon: UsersRound },
    { label: '推播訊息', path: '/broadcasts', icon: Send },
    { label: '自動回覆', path: '/auto-reply', icon: Bot },
    { label: '官方帳號', path: '/accounts', icon: Building2 },
];

/** 店家設定 */
export const settingsMenu: MenuItem[] = [
    { label: '團隊成員', path: '/team', icon: UserCog },
    { label: '操作紀錄', path: '/audit-logs', icon: History, minRole: 'Admin' },
];


/** 平台管理：只有平台管理員（LineConsole 自己）看得到 */
export const adminMenu: MenuItem[] = [{ label: '平台管理', path: '/admin', icon: ShieldCheck }];
