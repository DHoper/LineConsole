import { NavLink } from 'react-router-dom';

import { useAuth } from '@/features/auth/stores/useAuth';
import { cn } from '@/libs/ui/utils';
import { mainMenu, type MenuItem, settingsMenu } from '@/settings/menu';

function MenuLink({ item }: { item: MenuItem }) {
    const Icon = item.icon;
    return (
        <NavLink
            to={item.path}
            className={({ isActive }) =>
                cn(
                    'flex items-center gap-3 px-4 py-3 rounded-lg text-gray-600 hover:bg-gray-100 hover:text-primary',
                    isActive && 'bg-primary/10 text-primary font-semibold',
                )
            }
        >
            <Icon className="w-5 h-5" />
            {item.label}
        </NavLink>
    );
}

/** 左側選單：只放已經做好、能用的功能（還沒做的記在 docs/PLAN.md，不放選單） */
export default function Sidebar() {
    const { can } = useAuth();
    return (
        <aside className="w-64 h-screen bg-white border-r flex flex-col">
            <div className="p-6 font-bold text-xl text-primary">LineConsole</div>

            <nav className="px-2 space-y-1">
                {mainMenu.map((item) => (
                    <MenuLink key={item.label} item={item} />
                ))}
            </nav>

            <div className="px-6 pt-6 pb-2 text-xs font-medium text-gray-400">店家設定</div>
            <nav className="px-2 space-y-1" aria-label="店家設定">
                {settingsMenu.filter((item) => !item.minRole || can(item.minRole)).map((item) => (
                    <MenuLink key={item.label} item={item} />
                ))}
            </nav>
        </aside>
    );
}
