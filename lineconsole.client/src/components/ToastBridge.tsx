import { App } from 'antd';
import { useEffect } from 'react';

import { setToastApi } from '@/libs/ui/toast';

/** 讓 toast.success(...) 用到 App 裡的 message（才有全站的主題） */
export default function ToastBridge() {
    const { message } = App.useApp();
    useEffect(() => setToastApi(message), [message]);
    return null;
}
