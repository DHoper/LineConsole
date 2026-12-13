import { useQuery } from '@tanstack/react-query';
import { ExternalLink, Mail } from 'lucide-react';
import { useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';

import { Button } from '@/components/ui/button';
import { Input } from '@/components/ui/input';
import { ApiResponse } from '@/features/common/types/api';
import { axiosClient } from '@/libs/http/axiosClient';

interface SentEmail {
    id: string;
    to: string;
    subject: string;
    textBody: string;
    sentAt: string;
}

const timeFormat = new Intl.DateTimeFormat('zh-TW', { dateStyle: 'short', timeStyle: 'medium' });

/** 信裡的連結是完整網址（正式網域）；在展示站上改成站內路徑，點了留在這個網站 */
function toLocalLink(url: string) {
    try {
        const u = new URL(url);
        return u.pathname + u.search;
    } catch {
        return url;
    }
}

/**
 * 展示模式：信不會真的寄出，在這裡看寄給某個 Email 的信（驗證信、重設密碼、邀請）。
 * 一定要輸入收件人，不會列出所有人的信。
 */
export default function DemoEmailsPage() {
    const [params, setParams] = useSearchParams();
    const to = params.get('to') ?? '';
    const [input, setInput] = useState(to);

    const { data: emails, isFetching, isError } = useQuery({
        queryKey: ['demo-emails', to],
        queryFn: async () => (await axiosClient.get<ApiResponse<SentEmail[]>>('/demo/emails', { params: { to }, quiet: true })).data.data ?? [],
        enabled: !!to,
        refetchInterval: 5000,
    });

    return (
        <div className="min-h-screen bg-muted/40 px-4 py-10">
            <div className="max-w-2xl mx-auto space-y-6">
                <div className="flex items-center justify-between">
                    <h1 className="text-2xl font-bold flex items-center gap-2">
                        <Mail className="w-6 h-6 text-primary" />
                        寄出的信（展示模式）
                    </h1>
                    <Link to="/auth/login" className="text-sm text-primary underline">
                        回到登入
                    </Link>
                </div>
                <p className="text-sm text-muted-foreground">
                    展示模式不會真的寄信。輸入收件人的 Email，就能看到寄給他的驗證信、重設密碼信、邀請信，點裡面的連結繼續操作。
                </p>
                <form className="flex gap-2" onSubmit={(e) => {
                    e.preventDefault();
                    setParams(input.trim() ? { to: input.trim() } : {});
                }}>
                    <Input type="email" placeholder="收件人 Email" value={input} onChange={(e) => setInput(e.target.value)} />
                    <Button type="submit">查看</Button>
                </form>

                {isError && <p className="text-sm text-destructive">這個環境的信會真的寄出，這裡看不到。</p>}
                {to && !isFetching && emails?.length === 0 && <p className="text-sm text-muted-foreground">還沒有寄給 {to} 的信。</p>}

                <div className="space-y-4">
                    {emails?.map((m) => {
                        const links = m.textBody.match(/https?:\/\/\S+/g) ?? [];
                        const body = m.textBody.replace(/https?:\/\/\S+/g, '').replace(/：\s*$/gm, '');
                        return (
                            <article key={m.id} className="rounded-lg border bg-white p-5 shadow-sm space-y-3">
                                <div>
                                    <h2 className="font-semibold">{m.subject}</h2>
                                    <p className="text-xs text-muted-foreground">
                                        寄給 {m.to} ・ {timeFormat.format(new Date(m.sentAt))}
                                    </p>
                                </div>
                                <p className="text-sm whitespace-pre-line">{body.trim()}</p>
                                {links.map((l) => (
                                    <Button key={l} asChild size="sm">
                                        <Link to={toLocalLink(l)}>
                                            <ExternalLink className="w-4 h-4 mr-1" />
                                            打開信裡的連結
                                        </Link>
                                    </Button>
                                ))}
                            </article>
                        );
                    })}
                </div>
            </div>
        </div>
    );
}
