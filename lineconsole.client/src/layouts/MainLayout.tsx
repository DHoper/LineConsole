import { Button, Drawer, Grid, Layout } from 'antd';
import { Menu as MenuIcon, PanelLeftClose, PanelLeftOpen } from 'lucide-react';
import { useState } from 'react';
import { Outlet } from 'react-router-dom';

import AccountIssuesBanner from '@/features/accounts/components/AccountIssuesBanner';
import DemoBanner from '@/features/system/components/DemoBanner';
import SidebarMenu, { Logo } from '@/layouts/Sidebar';
import TheHeader from '@/layouts/TheHeader';

const COLLAPSED_KEY = 'lineconsole-sider-collapsed';

function readCollapsed() {
    try {
        return localStorage.getItem(COLLAPSED_KEY) === '1';
    } catch {
        return false;
    }
}

/**
 * 登入後的外框：
 * - 電腦（寬度 ≥ 992）：左邊固定選單，可以收成只剩圖示。
 * - 手機、平板：選單收進左上角「≡」按鈕，點了從左邊滑出來。
 */
export default function MainLayout() {
    const screens = Grid.useBreakpoint();
    const isDesktop = screens.lg !== false;
    const [collapsed, setCollapsed] = useState(readCollapsed);
    const [drawerOpen, setDrawerOpen] = useState(false);

    const toggleCollapsed = () => {
        setCollapsed((c) => {
            try {
                localStorage.setItem(COLLAPSED_KEY, c ? '0' : '1');
            } catch {
                /* 存不了就算了 */
            }
            return !c;
        });
    };

    return (
        <Layout style={{ minHeight: '100vh' }}>
            {isDesktop && (
                <Layout.Sider
                    width={228}
                    collapsedWidth={72}
                    collapsed={collapsed}
                    theme="light"
                    style={{ position: 'sticky', top: 0, height: '100vh', overflow: 'auto', borderInlineEnd: '1px solid #eef0ef' }}
                >
                    <Logo collapsed={collapsed} />
                    <SidebarMenu collapsed={collapsed} />
                </Layout.Sider>
            )}

            {!isDesktop && (
                <Drawer
                    placement="left"
                    open={drawerOpen}
                    onClose={() => setDrawerOpen(false)}
                    size={260}
                    closable={false}
                    styles={{ body: { padding: 0 } }}
                    title={null}
                >
                    <Logo />
                    <SidebarMenu onNavigate={() => setDrawerOpen(false)} />
                </Drawer>
            )}

            <Layout>
                <DemoBanner />
                <Layout.Header
                    style={{ position: 'sticky', top: 0, zIndex: 10, borderBottom: '1px solid #eef0ef', display: 'flex', alignItems: 'center', gap: 4 }}
                >
                    {isDesktop ? (
                        <Button
                            type="text"
                            aria-label={collapsed ? '展開選單' : '收起選單'}
                            icon={collapsed ? <PanelLeftOpen size={18} /> : <PanelLeftClose size={18} />}
                            onClick={toggleCollapsed}
                        />
                    ) : (
                        <Button type="text" aria-label="打開選單" icon={<MenuIcon size={20} />} onClick={() => setDrawerOpen(true)} />
                    )}
                    <TheHeader compact={!screens.md} />
                </Layout.Header>
                <Layout.Content className="p-3 sm:p-4 md:p-6">
                    <AccountIssuesBanner />
                    <Outlet />
                </Layout.Content>
            </Layout>
        </Layout>
    );
}
