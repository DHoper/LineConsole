import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, Empty, Flex, Input, Space, Spin, Typography } from 'antd';
import { ExternalLink, Mail } from 'lucide-react';
import { useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';

import AuthCard, { LinkButton } from '@/features/auth/components/AuthCard';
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

    const { data: emails, isFetching, isError, isLoading } = useQuery({
        queryKey: ['demo-emails', to],
        queryFn: async () => (await axiosClient.get<ApiResponse<SentEmail[]>>('/demo/emails', { params: { to }, quiet: true })).data.data ?? [],
        enabled: !!to,
        refetchInterval: 5000,
    });

    return (
        <AuthCard
            wide
            title={
                <span className="inline-flex items-center gap-2">
                    <Mail size={24} className="text-primary" />
                    寄出的信（展示模式）
                </span>
            }
            subtitle="展示模式不會真的寄信。輸入收件人的 Email，就能看到寄給他的驗證信、重設密碼信、邀請信，點裡面的連結繼續操作。"
        >
            <form
                onSubmit={(e) => {
                    e.preventDefault();
                    setParams(input.trim() ? { to: input.trim() } : {});
                }}
            >
                <Space.Compact className="w-full">
                    <Input type="email" size="large" placeholder="收件人 Email" value={input} onChange={(e) => setInput(e.target.value)} />
                    <Button type="primary" size="large" htmlType="submit" autoInsertSpace={false}>
                        查看
                    </Button>
                </Space.Compact>
            </form>

            {isError && <Alert type="warning" showIcon title="這個環境的信會真的寄出，這裡看不到。" />}
            {to && isLoading && (
                <div className="flex justify-center py-6">
                    <Spin />
                </div>
            )}
            {to && !isFetching && emails?.length === 0 && (
                <Empty
                    description={
                        <span>
                            還沒有寄給 {to} 的信。
                            <br />
                            <Typography.Text type="secondary" className="text-xs">
                                剛寄出的信幾秒內會出現在這裡。
                            </Typography.Text>
                        </span>
                    }
                />
            )}

            {(emails?.length ?? 0) > 0 && (
                <div className="space-y-4">
                    {emails!.map((m) => {
                        const links = m.textBody.match(/https?:\/\/\S+/g) ?? [];
                        const body = m.textBody.replace(/https?:\/\/\S+/g, '').replace(/：\s*$/gm, '');
                        return (
                            <Card key={m.id} size="small" type="inner" title={<span className="whitespace-normal">{m.subject}</span>}>
                                <div className="space-y-3">
                                    <Typography.Text type="secondary" className="block text-xs break-all">
                                        寄給 {m.to} ・ {timeFormat.format(new Date(m.sentAt))}
                                    </Typography.Text>
                                    <p className="text-sm whitespace-pre-line break-words">{body.trim()}</p>
                                    {links.length > 0 && (
                                        <Flex gap={8} wrap>
                                            {links.map((l) => (
                                                <LinkButton key={l} type="primary" to={toLocalLink(l)} icon={<ExternalLink size={16} />}>
                                                    打開信裡的連結
                                                </LinkButton>
                                            ))}
                                        </Flex>
                                    )}
                                </div>
                            </Card>
                        );
                    })}
                </div>
            )}

            <p className="text-sm text-center">
                <Link to="/auth/login">回到登入</Link>
            </p>
        </AuthCard>
    );
}
