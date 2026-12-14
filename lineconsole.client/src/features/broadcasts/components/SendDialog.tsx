import { Alert, Button, DatePicker, Descriptions, Flex, Grid, Modal, Radio, TimePicker, Typography } from 'antd';
import dayjs, { type Dayjs } from 'dayjs';
import { useState } from 'react';

import { LineCostTag } from '@/features/accounts/components/LineFeature';
import { isLightPlan } from '@/features/accounts/lib/lineCapabilities';
import { useCurrentAccount } from '@/features/accounts/stores/currentAccount';
import { formatNumber } from '@/features/friends/utils/format';

import { type AudienceEstimate, type MessageQuota } from '../api/broadcastsAPI';
import { defaultScheduleValue } from './broadcastText';

interface SendDialogProps {
    open: boolean;
    audienceLabel: string;
    estimate: AudienceEstimate | undefined;
    quota: MessageQuota | undefined;
    pending: boolean;
    onCancel: () => void;
    /** scheduledAt：ISO（UTC）；null＝立即發送 */
    onConfirm: (scheduledAt: string | null) => void;
}

/** 發送前最後確認：發給誰、多少人、會用掉多少則、剩下多少；選立即或預約 */
export default function SendDialog({ open, audienceLabel, estimate, quota, pending, onCancel, onConfirm }: SendDialogProps) {
    const [mode, setMode] = useState<'now' | 'later'>('now');
    const [when, setWhen] = useState<Dayjs | null>(() => dayjs(defaultScheduleValue()));
    // 手機太窄放不下「日期＋時間」同一個面板，拆成兩個選擇器
    const narrow = Grid.useBreakpoint().sm === false;
    const account = useCurrentAccount();
    const light = !!account && isLightPlan(account, quota);
    const count = estimate?.count ?? 0;
    const short = quota?.remaining != null && count > quota.remaining;
    const invalidWhen = mode === 'later' && (!when || !when.isValid() || when.valueOf() <= Date.now());

    return (
        <Modal
            open={open}
            title="確定要發送嗎？"
            onCancel={onCancel}
            width={{ xs: '100%', sm: 480 }}
            destroyOnHidden
            footer={
                <Flex wrap justify="end" gap={8}>
                    <Button onClick={onCancel}>再想想</Button>
                    <Button type="primary" loading={pending} disabled={pending || invalidWhen} onClick={() => onConfirm(mode === 'now' || !when ? null : when.toDate().toISOString())}>
                        {mode === 'now' ? '確定發送' : '確定預約'}
                    </Button>
                </Flex>
            }
        >
            <div className="space-y-4">
                <Flex align="center" justify="space-between" gap={8} wrap>
                    <Typography.Text type="secondary">發出去之後就收不回來了（LINE 不能收回推播）。</Typography.Text>
                    <LineCostTag cost="line" />
                </Flex>

                <div className="rounded-lg bg-black/[0.03] dark:bg-white/[0.05] p-3">
                    <Descriptions
                        column={1}
                        size="small"
                        styles={{ label: { width: '4rem' } }}
                        items={[
                            { key: 'to', label: '發給', children: <span className="font-medium">{audienceLabel}</span> },
                            {
                                key: 'count',
                                label: '人數',
                                children: estimate ? (
                                    <span className="font-medium">
                                        {estimate.approximate ? '約 ' : ''}
                                        {formatNumber(count)} 位
                                    </span>
                                ) : (
                                    '計算中…'
                                ),
                            },
                        ]}
                    />
                    <Typography.Text type="secondary" className="block text-xs mt-1">
                        會用掉約 {formatNumber(count)} 則（LINE 依收到的人數算，一次最多 5 段內容）
                        {quota?.available && quota.remaining != null && '，本月還剩 '}
                        {quota?.available && quota.remaining != null && (
                            <span className={`font-semibold ${short ? 'text-[#cf1322]' : 'text-[#05A046]'}`}>{formatNumber(quota.remaining)} 則</span>
                        )}
                    </Typography.Text>
                </div>

                {short && (
                    <Alert
                        type="warning"
                        showIcon
                        title={
                            light
                                ? '本月剩下的則數不夠，超過的部分會發送失敗。輕用量（免費）不能加購：可以先用分眾縮小對象、等下個月 1 號，或到 LINE 官方帳號後台升級中用量。'
                                : '本月剩下的則數不夠，超過的部分會發送失敗。可以先用分眾縮小對象，或到 LINE 官方帳號後台調高加購上限（加購另外收費）。'
                        }
                    />
                )}
                {count === 0 && estimate && <Alert type="error" showIcon title="目前沒有符合的好友，發送時如果還是沒有人，這則推播會標成失敗。" />}

                <div className="space-y-2">
                    <Typography.Text strong>什麼時候發</Typography.Text>
                    <Radio.Group
                        aria-label="什麼時候發"
                        className="!flex flex-col gap-2"
                        value={mode}
                        onChange={(e) => setMode(e.target.value)}
                        options={[
                            { value: 'now', label: '立即發送' },
                            { value: 'later', label: '預約時間' },
                        ]}
                    />
                    {mode === 'later' && (
                        <div className="pl-6 space-y-1">
                            {narrow ? (
                                <Flex gap={8}>
                                    <DatePicker
                                        id="schedule-at"
                                        aria-label="預約時間"
                                        className="flex-1"
                                        format="YYYY/MM/DD"
                                        allowClear={false}
                                        inputReadOnly
                                        value={when}
                                        status={invalidWhen ? 'error' : undefined}
                                        disabledDate={(d) => d.isBefore(dayjs(), 'day')}
                                        onChange={(d) => d && setWhen((w) => d.hour(w?.hour() ?? 0).minute(w?.minute() ?? 0).second(0).millisecond(0))}
                                    />
                                    <TimePicker
                                        aria-label="預約時間（幾點幾分）"
                                        className="w-28"
                                        format="HH:mm"
                                        minuteStep={5}
                                        allowClear={false}
                                        inputReadOnly
                                        needConfirm={false}
                                        value={when}
                                        status={invalidWhen ? 'error' : undefined}
                                        onChange={(t) => t && setWhen((w) => (w ?? t).hour(t.hour()).minute(t.minute()).second(0))}
                                    />
                                </Flex>
                            ) : (
                                <DatePicker
                                    id="schedule-at"
                                    aria-label="預約時間"
                                    showTime={{ format: 'HH:mm', minuteStep: 5 }}
                                    format="YYYY/MM/DD HH:mm"
                                    className="w-64"
                                    allowClear={false}
                                    value={when}
                                    status={invalidWhen ? 'error' : undefined}
                                    disabledDate={(d) => d.isBefore(dayjs(), 'day')}
                                    onChange={(d) => setWhen(d)}
                                    needConfirm={false}
                                />
                            )}
                            <Typography.Text type={invalidWhen ? 'danger' : 'secondary'} className="block text-xs">
                                {invalidWhen ? '請選一個還沒到的時間。' : ''}時間是你電腦的時區。預約後要修改內容，請先取消預約。
                            </Typography.Text>
                        </div>
                    )}
                </div>
            </div>
        </Modal>
    );
}
