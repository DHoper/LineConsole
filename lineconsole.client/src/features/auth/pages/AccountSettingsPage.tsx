import { yupResolver } from '@hookform/resolvers/yup';
import { Alert, Avatar, Button, Card, Flex, Form, Input, Modal, Typography } from 'antd';
import { KeyRound, LogOut } from 'lucide-react';
import { useState } from 'react';
import { Controller, useForm } from 'react-hook-form';
import { useNavigate } from 'react-router-dom';
import * as yup from 'yup';

import Page from '@/components/Page';
import { authAPI } from '@/features/auth/api/authAPI';
import { useAuth } from '@/features/auth/stores/useAuth';
import { brandGreen } from '@/libs/ui/theme';
import { toast } from '@/libs/ui/toast';

import { passwordRule } from '../utils';

const schema = yup.object({
    currentPassword: yup.string().required('請輸入目前的密碼'),
    newPassword: passwordRule,
    confirmPassword: yup.string().oneOf([yup.ref('newPassword')], '兩次輸入的密碼不一樣').required('請再輸入一次新密碼'),
});

const labels = { currentPassword: '目前的密碼', newPassword: '新密碼（至少 8 個字元，要有數字）', confirmPassword: '再輸入一次新密碼' } as const;

/** 個人帳號設定：改密碼、登出所有裝置 */
export default function AccountSettingsPage() {
    const navigate = useNavigate();
    const { user, signedIn, logout } = useAuth();
    const [confirmEverywhere, setConfirmEverywhere] = useState(false);
    const {
        control,
        handleSubmit,
        reset,
        formState: { errors, isSubmitting },
    } = useForm({ resolver: yupResolver(schema), mode: 'onTouched', defaultValues: { currentPassword: '', newPassword: '', confirmPassword: '' } });

    const onSubmit = async (form: { currentPassword: string; newPassword: string }) => {
        try {
            const res = await authAPI.changePassword(form.currentPassword, form.newPassword);
            if (res.data) signedIn(res.data.user);
            reset();
            toast.success('密碼已更新，其他裝置都已登出');
        } catch {
            // 錯誤訊息由 HTTP 客戶端顯示
        }
    };

    const signOutEverywhere = async () => {
        await authAPI.signOutEverywhere();
        await logout();
        toast.success('所有裝置都已登出');
        navigate('/auth/login');
    };

    return (
        <Page title="帳號設定" description="你自己的登入資料：改密碼、把所有裝置登出" width="narrow">
            <Card>
                <Flex align="center" gap={16}>
                    <Avatar size={56} style={{ background: brandGreen, flexShrink: 0 }}>
                        {user?.displayName?.slice(0, 1) ?? '?'}
                    </Avatar>
                    <div className="min-w-0">
                        <Typography.Text strong className="block text-base">
                            {user?.displayName}
                        </Typography.Text>
                        <Typography.Text type="secondary" className="block break-all">
                            {user?.email}
                        </Typography.Text>
                    </div>
                </Flex>
            </Card>

            <Card
                title={
                    <span className="inline-flex items-center gap-2">
                        <KeyRound size={18} />
                        修改密碼
                    </span>
                }
            >
                <Form layout="vertical" onFinish={() => handleSubmit(onSubmit)()} disabled={isSubmitting} requiredMark={false} className="max-w-md">
                    {(['currentPassword', 'newPassword', 'confirmPassword'] as const).map((name) => (
                        <Form.Item key={name} label={labels[name]} htmlFor={name} validateStatus={errors[name] ? 'error' : undefined} help={errors[name]?.message}>
                            <Controller
                                name={name}
                                control={control}
                                render={({ field }) => (
                                    <Input.Password {...field} id={name} autoComplete={name === 'currentPassword' ? 'current-password' : 'new-password'} />
                                )}
                            />
                        </Form.Item>
                    ))}
                    <Alert type="info" showIcon className="mb-4" title="改好之後，其他裝置都會被登出，要用新密碼重新登入。" />
                    <Button type="primary" htmlType="submit" loading={isSubmitting}>
                        {isSubmitting ? '更新中...' : '更新密碼'}
                    </Button>
                </Form>
            </Card>

            <Card
                title={
                    <span className="inline-flex items-center gap-2">
                        <LogOut size={18} />
                        登出所有裝置
                    </span>
                }
            >
                <Flex vertical align="start" gap={16}>
                    <Typography.Paragraph type="secondary" style={{ margin: 0 }}>
                        手機或電腦遺失、或在別人的電腦登入忘了登出時使用。所有裝置（包含這台）都要重新登入。
                    </Typography.Paragraph>
                    <Button danger onClick={() => setConfirmEverywhere(true)}>
                        登出所有裝置
                    </Button>
                </Flex>
            </Card>

            <Modal
                open={confirmEverywhere}
                title="登出所有裝置？"
                onCancel={() => setConfirmEverywhere(false)}
                footer={
                    <Flex justify="end" gap={8} wrap>
                        <Button onClick={() => setConfirmEverywhere(false)} autoInsertSpace={false}>
                            取消
                        </Button>
                        <Button type="primary" danger onClick={signOutEverywhere}>
                            登出所有裝置
                        </Button>
                    </Flex>
                }
            >
                <Typography.Paragraph type="secondary">包含現在這台，所有地方都要重新登入。</Typography.Paragraph>
            </Modal>
        </Page>
    );
}
