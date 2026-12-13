import { Typography } from 'antd';
import type { ReactNode } from 'react';

import { cn } from '@/libs/ui/utils';

interface PageProps {
    title: ReactNode;
    /** 標題下面一行白話說明：這一頁是做什麼的 */
    description?: ReactNode;
    /** 右上角的按鈕（手機上會排到標題下面） */
    extra?: ReactNode;
    /** 內容最寬多少：narrow 表單類、normal 一般、wide 表格多的頁面 */
    width?: 'narrow' | 'normal' | 'wide';
    children: ReactNode;
    className?: string;
}

const widths = { narrow: 'max-w-3xl', normal: 'max-w-5xl', wide: 'max-w-7xl' };

/** 每一頁共用的外框：標題、說明、右上角按鈕，內容之間固定間距 */
export default function Page({ title, description, extra, width = 'normal', children, className }: PageProps) {
    return (
        <div className={cn('mx-auto w-full space-y-4 md:space-y-6', widths[width], className)}>
            <div className="flex flex-col gap-3 sm:flex-row sm:items-start sm:justify-between">
                <div className="min-w-0">
                    <Typography.Title level={3} style={{ margin: 0 }}>
                        {title}
                    </Typography.Title>
                    {description && (
                        <Typography.Paragraph type="secondary" style={{ margin: '4px 0 0' }}>
                            {description}
                        </Typography.Paragraph>
                    )}
                </div>
                {extra && <div className="flex flex-wrap items-center gap-2 shrink-0">{extra}</div>}
            </div>
            {children}
        </div>
    );
}
