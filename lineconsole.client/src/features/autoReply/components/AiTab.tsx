import { Alert, Button, Card, Flex, Form, Input, Progress, Select, Statistic, Switch, Tag } from 'antd';
import { Send, ShieldCheck, Sparkles, UserRound } from 'lucide-react';
import { useState } from 'react';
import { Link } from 'react-router-dom';

import { formatNumber } from '@/features/friends/utils/format';
import { useTags } from '@/features/tags/api/tagsAPI';
import { TagChip } from '@/features/tags/components/TagChip';
import { toast } from '@/libs/ui/toast';

import { type AiTestResult, AUTO_REPLY_LIMITS, type AutoReplySettings, useAutoReplyActions } from '../api/autoReplyAPI';

const NO_TAG = 'none';

const EXAMPLE = `店名：
地址：（怎麼走、附近的捷運站或停車場）
營業時間以「營業時間外」分頁的設定為準
菜單和價格：
付款方式：
可不可以帶寵物、有沒有插座、Wi-Fi：
外帶、外送：
常見問題：`;

/**
 * AI 客服：關鍵字對不到時，讓 AI 照店家資料回答。
 * 只照這裡寫的資料回答，不知道的就請店員處理（貼標籤，店員到好友管理篩選）。
 */
export default function AiTab({ accountId, settings }: { accountId: string; settings: AutoReplySettings }) {
    const [enabled, setEnabled] = useState(settings.aiEnabled);
    const [knowledge, setKnowledge] = useState(settings.aiKnowledge);
    const [handoffTagId, setHandoffTagId] = useState<string | null>(settings.aiHandoffTagId);
    const [outsideHoursOnly, setOutsideHoursOnly] = useState(settings.aiOutsideHoursOnly);
    const { data: tags = [] } = useTags(accountId);
    const { saveAi } = useAutoReplyActions(accountId);
    const usage = settings.ai;
    const handoffTag = tags.find((t) => t.id === handoffTagId);
    const usedUp = usage.usedThisMonth >= usage.monthlyLimit;
    const percent = Math.min(100, (usage.usedThisMonth / Math.max(1, usage.monthlyLimit)) * 100);

    const save = () => {
        if (enabled && !knowledge.trim()) {
            toast.warning('開啟 AI 客服前，請先填店家資料');
            return;
        }
        saveAi.mutate(
            { enabled, knowledge, handoffTagId, outsideHoursOnly },
            { onSuccess: () => toast.success(enabled ? '已儲存，AI 客服開始幫你回覆' : '已儲存（AI 客服目前關閉）') },
        );
    };

    return (
        <div className="grid grid-cols-1 gap-4 lg:grid-cols-[minmax(0,1fr)_360px] md:gap-6">
            <div className="min-w-0 space-y-4">
                {!usage.available && <Alert type="warning" showIcon role="alert" title={`${usage.unavailableReason ?? 'AI 客服暫時不能用'}。店家資料可以先填好存起來。`} />}

                <Card
                    title={
                        <span className="inline-flex items-center gap-2">
                            <Sparkles size={16} className="text-[#05A046]" />
                            <label htmlFor="ai-enabled">AI 客服</label>
                        </span>
                    }
                    extra={
                        <Flex align="center" gap={8}>
                            <span className="text-sm text-gray-500">{enabled ? '開啟' : '關閉'}</span>
                            <Switch id="ai-enabled" checked={enabled} onChange={setEnabled} disabled={!usage.available && !enabled} />
                        </Flex>
                    }
                >
                    <p className="mb-4 text-sm text-gray-500">
                        客人傳的話對不到關鍵字時，由 AI 照你寫的店家資料回答。資料裡沒寫的、要訂位或客訴的，AI 會請客人稍等，交給店員處理。
                    </p>
                    <Form layout="vertical" component={false}>
                        <Form.Item label="店家資料" htmlFor="ai-knowledge">
                            <Input.TextArea
                                id="ai-knowledge"
                                rows={14}
                                maxLength={AUTO_REPLY_LIMITS.knowledge}
                                placeholder={EXAMPLE}
                                value={knowledge}
                                onChange={(e) => setKnowledge(e.target.value)}
                            />
                            <div className="mt-1 flex items-start justify-between gap-3 text-xs text-gray-500">
                                <span>一行寫一件事最清楚。營業時間不用寫，AI 會看「營業時間外」分頁的設定。價格、活動有變記得回來改。</span>
                                <span className="shrink-0 tabular-nums">
                                    {knowledge.length} / {AUTO_REPLY_LIMITS.knowledge}
                                </span>
                            </div>
                        </Form.Item>

                        <Form.Item
                            label="要找真人時，幫客人貼這個標籤"
                            htmlFor="ai-handoff"
                            help={
                                handoffTag ? (
                                    <>
                                        到
                                        <Link to={`/friends?tag=${handoffTag.id}`} className="underline underline-offset-2 mx-0.5">
                                            好友管理
                                        </Link>
                                        篩選 <TagChip tag={handoffTag} className="align-middle" /> 就知道誰在等你回覆。
                                    </>
                                ) : (
                                    '建議先到「標籤」頁新增一個「需要真人回覆」，店員每天看一下就不會漏掉客人。'
                                )
                            }
                        >
                            <Select
                                id="ai-handoff"
                                className="w-full sm:max-w-72"
                                value={handoffTagId ?? NO_TAG}
                                onChange={(v: string) => setHandoffTagId(v === NO_TAG ? null : v)}
                                options={[{ value: NO_TAG, label: '不貼標籤' }, ...tags.map((t) => ({ value: t.id, label: t.name }))]}
                            />
                        </Form.Item>

                        <div className="flex items-start justify-between gap-4 rounded-lg border border-gray-200 p-3">
                            <div>
                                <label htmlFor="ai-outside" className="text-sm font-medium">
                                    只在休息時間用 AI
                                </label>
                                <p className="m-0 mt-0.5 text-xs text-gray-500">營業時間由店員自己回，休息時間才讓 AI 先回答（營業時間在「營業時間外」分頁設定）。</p>
                            </div>
                            <Switch id="ai-outside" checked={outsideHoursOnly} onChange={setOutsideHoursOnly} />
                        </div>
                    </Form>

                    <Alert
                        className="mt-4"
                        type="info"
                        showIcon
                        icon={<ShieldCheck size={16} />}
                        title={`開啟後，客人傳的訊息、最近幾句對話和你填的店家資料，會送到 AI 服務（${usage.provider}）產生回答。`}
                    />
                </Card>

                <Flex justify="end">
                    <Button type="primary" autoInsertSpace={false} onClick={save} loading={saveAi.isPending}>
                        儲存
                    </Button>
                </Flex>
            </div>

            <div className="min-w-0 space-y-4 self-start lg:sticky lg:top-6">
                <Card title="本月 AI 回覆次數" size="small">
                    <p className="mb-3 text-xs text-gray-500">整個工作區一起算（含試問），每月 1 號重新計算。</p>
                    <Statistic
                        value={usage.usedThisMonth}
                        formatter={(v) => formatNumber(Number(v))}
                        suffix={<span className="text-base text-gray-500">/ {formatNumber(usage.monthlyLimit)}</span>}
                    />
                    <Progress percent={percent} showInfo={false} status={usedUp ? 'exception' : 'normal'} aria-hidden />
                    <p className="m-0 mt-1 text-xs text-gray-500">用完之後 AI 先不回答，改用休息時間的自動回覆（有開的話）。</p>
                </Card>

                <TryAi accountId={accountId} disabled={!usage.available} />
            </div>
        </div>
    );
}

/** 試問 AI：用「已儲存」的店家資料回答，不會傳給客人 */
function TryAi({ accountId, disabled }: { accountId: string; disabled: boolean }) {
    const [question, setQuestion] = useState('');
    const [result, setResult] = useState<{ question: string; answer: AiTestResult } | null>(null);
    const { testAi } = useAutoReplyActions(accountId);

    const ask = (e: React.FormEvent) => {
        e.preventDefault();
        const q = question.trim();
        if (!q) return;
        testAi.mutate(q, {
            onSuccess: (r) => {
                if (r.data) setResult({ question: q, answer: r.data });
                setQuestion('');
            },
        });
    };

    return (
        <Card title="試問 AI" size="small">
            <p className="mb-3 text-xs text-gray-500">扮演客人問一句，看 AI 會怎麼回。用的是已經儲存的店家資料，不會傳給任何客人。</p>
            <div className="space-y-3">
                {result && (
                    <div className="space-y-2 rounded-lg bg-[#8cabd9] p-3 text-sm" aria-live="polite">
                        <div className="flex justify-end">
                            <p className="m-0 max-w-[85%] rounded-2xl rounded-tr-sm bg-[#06c755] px-3 py-2 text-white whitespace-pre-wrap break-words">{result.question}</p>
                        </div>
                        <div className="flex">
                            <p className="m-0 max-w-[85%] rounded-2xl rounded-tl-sm bg-white px-3 py-2 text-[#111] whitespace-pre-wrap break-words">{result.answer.reply}</p>
                        </div>
                        {result.answer.needsHuman && (
                            <Tag color="orange" icon={<UserRound size={12} className="mr-1 inline" />} className="m-0">
                                會轉給店員（貼標籤）
                            </Tag>
                        )}
                    </div>
                )}
                <form onSubmit={ask}>
                    <Flex gap={8}>
                        <Input
                            aria-label="想問 AI 的問題"
                            className="flex-1 min-w-0"
                            maxLength={AUTO_REPLY_LIMITS.question}
                            placeholder="例如：可以帶狗狗嗎？"
                            value={question}
                            disabled={disabled}
                            onChange={(e) => setQuestion(e.target.value)}
                        />
                        <Button
                            type="primary"
                            htmlType="submit"
                            aria-label="問 AI"
                            icon={<Send size={16} />}
                            loading={testAi.isPending}
                            disabled={disabled || !question.trim()}
                        />
                    </Flex>
                </form>
            </div>
        </Card>
    );
}
