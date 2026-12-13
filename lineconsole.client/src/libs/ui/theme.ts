import type { ThemeConfig } from 'antd';

/** LINE 的品牌綠（標誌、選單上目前所在的那一頁） */
export const brandGreen = '#06C755';

/**
 * Ant Design 的外觀設定（全站共用）。
 * 主色比 LINE 綠深一點：白字放在按鈕上才看得清楚。
 */
export const theme: ThemeConfig = {
    token: {
        colorPrimary: '#05A046',
        colorInfo: '#1677ff',
        colorLink: '#05A046',
        borderRadius: 8,
        fontFamily:
            '"PingFang TC", "Noto Sans TC", "Microsoft JhengHei", -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, sans-serif',
        colorBgLayout: '#f4f6f5',
    },
    components: {
        Layout: { siderBg: '#ffffff', headerBg: '#ffffff', headerPadding: '0 16px', headerHeight: 56 },
        Menu: { itemSelectedBg: '#e8f7ee', itemSelectedColor: '#058a3c', itemBorderRadius: 8, itemMarginInline: 8, activeBarBorderWidth: 0 },
        Card: { headerFontSize: 16 },
        Table: { headerBg: '#fafbfa' },
    },
};
