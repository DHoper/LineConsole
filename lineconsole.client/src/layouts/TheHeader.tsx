import { Avatar, Button, Dropdown, type MenuProps, Typography } from 'antd';
import { Building2, Check, ChevronDown, LogOut, Plus, Settings, Store } from 'lucide-react';
import { useNavigate } from 'react-router-dom';

import { useAccounts } from '@/features/accounts/api/accountsAPI';
import { useCurrentAccount, useCurrentAccountStore } from '@/features/accounts/stores/currentAccount';
import { useAuth } from '@/features/auth/stores/useAuth';
import { roleNames } from '@/features/auth/types';

// 名字的第一個字（大頭貼用）
const getInitial = (name?: string) => {
    if (!name) return 'U';
    const char = name.trim().charAt(0);
    return /^[A-Za-z0-9一-龥]$/.test(char) ? char.toUpperCase() : 'U';
};

/** 上方列：左邊切換店家、官方帳號；右邊個人選單。compact = 手機（店家切換收進個人選單） */
export default function TheHeader({ compact = false }: { compact?: boolean }) {
    const navigate = useNavigate();
    const { user, logout, workspace, workspaces, switchWorkspace, can } = useAuth();

    const currentChannel = useCurrentAccount();
    const setAccountId = useCurrentAccountStore((s) => s.setAccountId);
    const { data: accounts = [] } = useAccounts(!!user);

    if (!user) return null;

    const handleLogout = async () => {
        await logout();
        navigate('/auth/login');
    };

    const workspaceItems: MenuProps['items'] = [
        {
            type: 'group',
            label: '店家',
            children: workspaces.map((w) => ({
                key: `ws:${w.id}`,
                label: (
                    <span className="flex items-center justify-between gap-6">
                        <span className="truncate">{w.name}</span>
                        <span className="flex items-center gap-1 text-xs text-gray-500">
                            {roleNames[w.role]}
                            {w.id === workspace?.id && <Check size={14} className="text-primary" />}
                        </span>
                    </span>
                ),
                onClick: () => w.id !== workspace?.id && switchWorkspace(w.id),
            })),
        },
        { type: 'divider' },
        { key: 'team', icon: <Settings size={16} />, label: '團隊與店家設定', onClick: () => navigate('/team') },
    ];

    const accountItems: MenuProps['items'] = [
        ...accounts.map((account) => ({
            key: `acc:${account.id}`,
            label: (
                <span className="flex items-center justify-between gap-6">
                    <span className="truncate">{account.channelName}</span>
                    {account.id === currentChannel?.id && <Check size={14} className="text-primary" />}
                </span>
            ),
            onClick: () => setAccountId(account.id),
        })),
        { type: 'divider' as const },
        { key: 'manage', icon: <Building2 size={16} />, label: '管理官方帳號', onClick: () => navigate('/accounts') },
    ];

    const userItems: MenuProps['items'] = [
        {
            key: 'me',
            disabled: true,
            label: (
                <div className="py-1">
                    <div className="font-medium text-gray-900 truncate">{user.displayName || '未命名使用者'}</div>
                    <div className="text-xs text-gray-500 truncate">{user.email}</div>
                </div>
            ),
        },
        { type: 'divider' },
        ...(compact && workspace && workspaces.length > 0
            ? [{ key: 'ws', icon: <Store size={16} />, label: `店家：${workspace.name}`, children: (workspaceItems[0] as { children: MenuProps['items'] }).children }, { type: 'divider' as const }]
            : []),
        { key: 'settings', icon: <Settings size={16} />, label: '帳號設定', onClick: () => navigate('/settings/account') },
        { key: 'logout', icon: <LogOut size={16} />, label: '登出', onClick: handleLogout },
    ];

    return (
        <div className="flex flex-1 items-center justify-between gap-2 min-w-0">
            <div className="flex items-center gap-1 min-w-0">
                {!compact && workspace && (
                    <>
                        <Dropdown menu={{ items: workspaceItems }} trigger={['click']}>
                            <Button type="text" aria-label="切換店家" icon={<Store size={16} />}>
                                <span className="truncate max-w-[10rem]" title={workspace.name}>{workspace.name}</span>
                                <ChevronDown size={14} />
                            </Button>
                        </Dropdown>
                        <Typography.Text type="secondary">/</Typography.Text>
                    </>
                )}

                {currentChannel ? (
                    <Dropdown menu={{ items: accountItems }} trigger={['click']}>
                        <Button type="text" aria-label="切換官方帳號">
                            <span className="inline-block h-2.5 w-2.5 rounded-full bg-green-500" />
                            <span className="truncate max-w-[9rem] sm:max-w-[12rem] font-medium" title={currentChannel.channelName}>
                                {currentChannel.channelName}
                            </span>
                            <ChevronDown size={14} />
                        </Button>
                    </Dropdown>
                ) : can('Admin') ? (
                    <Button size="small" icon={<Plus size={14} />} onClick={() => navigate('/accounts')}>
                        綁定 LINE 官方帳號
                    </Button>
                ) : (
                    <Typography.Text type="secondary" className="text-sm">這個店家還沒有官方帳號</Typography.Text>
                )}
            </div>

            <Dropdown menu={{ items: userItems }} trigger={['click']} placement="bottomRight">
                <Button type="text" shape="circle" aria-label="個人選單" style={{ padding: 0 }}>
                    <Avatar size={32} style={{ background: '#e8f7ee', color: '#058a3c', fontWeight: 600 }}>
                        {getInitial(user.displayName || user.email)}
                    </Avatar>
                </Button>
            </Dropdown>
        </div>
    );
}
