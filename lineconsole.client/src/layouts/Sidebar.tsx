import { Menu, type MenuProps } from 'antd';
import { Link, useLocation } from 'react-router-dom';

import { useAuth } from '@/features/auth/stores/useAuth';
import { brandGreen } from '@/libs/ui/theme';
import { adminMenu, mainMenu, type MenuItem, settingsMenu } from '@/settings/menu';

/** 目前網址屬於哪一個選單項目（例如 /broadcasts/12 → /broadcasts） */
function selectedKey(pathname: string, items: MenuItem[]) {
    return items.map((i) => i.path).filter((p) => pathname === p || pathname.startsWith(p + '/')).sort((a, b) => b.length - a.length)[0];
}

/** 左邊的 LineConsole 標誌 */
export function Logo({ collapsed }: { collapsed?: boolean }) {
    return (
        <div className="flex h-14 items-center gap-2 px-5 font-bold text-lg" style={{ color: brandGreen }}>
            <span className="inline-flex h-8 w-8 shrink-0 items-center justify-center rounded-lg text-white text-sm" style={{ background: brandGreen }}>
                LC
            </span>
            {!collapsed && <span className="truncate">LineConsole</span>}
        </div>
    );
}

/**
 * 左側選單：只放已經做好、能用的功能（還沒做的記在 docs/PLAN.md，不放選單）。
 * 電腦上放在左邊；手機上放在從左邊滑出來的抽屜裡（onNavigate 用來關抽屜）。
 */
export default function SidebarMenu({ collapsed, onNavigate }: { collapsed?: boolean; onNavigate?: () => void }) {
    const { can, user } = useAuth();
    const { pathname } = useLocation();

    const settings = settingsMenu.filter((item) => !item.minRole || can(item.minRole));
    const admin = user?.role === 'Admin' ? adminMenu : [];
    const toItem = (item: MenuItem) => {
        const Icon = item.icon;
        // 用真的連結：可以按中鍵、右鍵「在新分頁開啟」
        return { key: item.path, icon: <Icon size={18} />, label: <Link to={item.path} onClick={onNavigate}>{item.label}</Link> };
    };

    const items: MenuProps['items'] = [
        ...mainMenu.map(toItem),
        { type: 'divider' },
        { type: 'group', key: 'settings', label: collapsed ? null : '店家設定', children: settings.map(toItem) },
        ...(admin.length
            ? [{ type: 'divider' as const }, { type: 'group' as const, key: 'admin', label: collapsed ? null : 'LineConsole', children: admin.map(toItem) }]
            : []),
    ];

    const current = selectedKey(pathname, [...mainMenu, ...settings, ...admin]);

    return (
        <nav aria-label="主選單">
            <Menu
                mode="inline"
                inlineCollapsed={collapsed}
                selectedKeys={current ? [current] : []}
                items={items}
                style={{ borderInlineEnd: 'none' }}
            />
        </nav>
    );
}
