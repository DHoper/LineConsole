import { Alert, Button, type ButtonProps, Card, Typography } from 'antd';
import { CheckCircle2, MessageCircle } from 'lucide-react';
import type { ReactNode } from 'react';
import { Link, useNavigate } from 'react-router-dom';

import { useSystemInfo } from '@/features/system/api/systemAPI';
import { brandGreen } from '@/libs/ui/theme';
import { cn } from '@/libs/ui/utils';

const benefits = [
    '一個後台管理所有 LINE 官方帳號，不用一直切換',
    '圖文選單、群發訊息、好友名單，在電腦或手機上都能弄',
    '邀請店員一起管理，誰做了什麼都有紀錄',
];

function Brand({ inverted }: { inverted?: boolean }) {
    return (
        <Link to="/" className="inline-flex items-center gap-2 text-xl font-bold" style={{ color: inverted ? '#fff' : brandGreen }}>
            <span
                className="inline-flex h-9 w-9 items-center justify-center rounded-lg text-sm"
                style={inverted ? { background: 'rgba(255,255,255,0.2)', color: '#fff' } : { background: brandGreen, color: '#fff' }}
            >
                LC
            </span>
            LineConsole
        </Link>
    );
}

/**
 * 登入、註冊、忘記密碼…這些不用登入的頁面共用的外框。
 * 電腦上左邊是 LINE 綠的品牌區、右邊是表單；手機上只有表單。
 */
export default function AuthCard({
    title,
    subtitle,
    children,
    wide,
}: {
    title: ReactNode;
    subtitle?: ReactNode;
    children: ReactNode;
    /** 內容比較多（例如「寄出的信」）時放寬一點 */
    wide?: boolean;
}) {
    return (
        <div className="min-h-screen w-full lg:grid lg:grid-cols-[minmax(0,5fr)_minmax(0,7fr)]" style={{ background: '#f4f6f5' }}>
            <aside
                className="relative hidden overflow-hidden lg:flex lg:flex-col lg:justify-between p-12 text-white"
                style={{ background: `linear-gradient(150deg, ${brandGreen} 0%, #05a046 55%, #04803a 100%)` }}
            >
                <div aria-hidden className="pointer-events-none absolute -right-24 -top-24 h-80 w-80 rounded-full bg-white/10" />
                <div aria-hidden className="pointer-events-none absolute -bottom-32 -left-16 h-96 w-96 rounded-full bg-white/5" />
                <Brand inverted />
                <div className="relative max-w-md space-y-6">
                    <MessageCircle size={40} strokeWidth={1.5} className="opacity-90" />
                    <h2 className="text-3xl font-bold leading-snug">
                        LINE 官方帳號
                        <br />
                        交給一個後台就好
                    </h2>
                    <ul className="space-y-3 text-base text-white/90">
                        {benefits.map((b) => (
                            <li key={b} className="flex items-start gap-3">
                                <CheckCircle2 size={20} className="mt-0.5 shrink-0" />
                                <span>{b}</span>
                            </li>
                        ))}
                    </ul>
                </div>
                <p className="relative text-sm text-white/70">© LineConsole</p>
            </aside>

            <main className="flex min-h-screen flex-col items-center justify-center px-4 py-8 sm:px-6 lg:py-12">
                <div className={cn('w-full', wide ? 'max-w-2xl' : 'max-w-md')}>
                    <div className="mb-6 flex justify-center lg:hidden">
                        <Brand />
                    </div>
                    <Card variant="borderless" className="shadow-sm" styles={{ body: { padding: 'clamp(20px, 5vw, 32px)' } }}>
                        <div className="mb-6 space-y-1">
                            <Typography.Title level={3} style={{ margin: 0 }}>
                                {title}
                            </Typography.Title>
                            {subtitle && (
                                <Typography.Paragraph type="secondary" style={{ margin: 0 }}>
                                    {subtitle}
                                </Typography.Paragraph>
                            )}
                        </div>
                        <div className="space-y-5">{children}</div>
                    </Card>
                </div>
            </main>
        </div>
    );
}

/** 展示、開發模式：信不會真的寄出，給一個「看寄出的信」的連結 */
export function DemoOutboxLink({ email }: { email?: string }) {
    const { data: system } = useSystemInfo();
    if (!system?.emailOutbox) return null;
    const href = email ? `/demo/emails?to=${encodeURIComponent(email)}` : '/demo/emails';
    return (
        <Alert
            type="warning"
            showIcon
            className="text-left"
            title={
                <span>
                    展示模式不會真的寄信：
                    <Link to={href} className="underline font-medium ml-1">
                        打開「寄出的信」
                    </Link>
                    ，點信裡的連結就好。
                </span>
            }
        />
    );
}

/** 結果畫面（寄出信了、完成了、失敗了）：大圖示＋說明＋按鈕，置中 */
export function AuthResult({ icon, children }: { icon: ReactNode; children: ReactNode }) {
    return (
        <div className="flex flex-col items-center gap-4 py-2 text-center">
            {icon}
            {children}
        </div>
    );
}

/** 長得像按鈕的站內連結（點了不重新整理頁面） */
export function LinkButton({ to, ...props }: Omit<ButtonProps, 'href'> & { to: string }) {
    const navigate = useNavigate();
    return (
        <Button
            {...props}
            href={to}
            onClick={(e) => {
                if (e.metaKey || e.ctrlKey || e.shiftKey) return;
                e.preventDefault();
                navigate(to);
            }}
        />
    );
}
