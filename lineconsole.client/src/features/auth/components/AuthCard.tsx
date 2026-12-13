import { Link } from 'react-router-dom';

import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card';
import { useSystemInfo } from '@/features/system/api/systemAPI';

/** 登入、註冊、忘記密碼…這些不用登入的頁面共用的外框 */
export default function AuthCard({ title, subtitle, children }: { title: string; subtitle?: React.ReactNode; children: React.ReactNode }) {
    return (
        <div className="min-h-screen flex flex-col items-center justify-center bg-muted/40 px-4 py-10">
            <Link to="/" className="mb-6 text-2xl font-bold text-primary">
                LineConsole
            </Link>
            <Card className="w-full max-w-md shadow-md border border-border">
                <CardHeader className="space-y-1 pb-0">
                    <CardTitle className="text-2xl text-center">{title}</CardTitle>
                    {subtitle && <p className="text-sm text-muted-foreground text-center">{subtitle}</p>}
                </CardHeader>
                <CardContent className="pt-4 space-y-5">{children}</CardContent>
            </Card>
        </div>
    );
}

/** 展示、開發模式：信不會真的寄出，給一個「看寄出的信」的連結 */
export function DemoOutboxLink({ email }: { email?: string }) {
    const { data: system } = useSystemInfo();
    if (!system?.emailOutbox) return null;
    const href = email ? `/demo/emails?to=${encodeURIComponent(email)}` : '/demo/emails';
    return (
        <p className="rounded-md border border-amber-200 bg-amber-50 p-2 text-xs text-amber-900">
            展示模式不會真的寄信：
            <Link to={href} className="underline font-medium ml-1">
                打開「寄出的信」
            </Link>
            ，點信裡的連結就好。
        </p>
    );
}
