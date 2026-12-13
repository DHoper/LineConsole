import 'dayjs/locale/zh-tw';

import { StyleProvider } from '@ant-design/cssinjs';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { ReactQueryDevtools } from '@tanstack/react-query-devtools';
import { App as AntApp, ConfigProvider } from 'antd';
import zhTW from 'antd/locale/zh_TW';
import dayjs from 'dayjs';
import { BrowserRouter } from 'react-router-dom';

import ToastBridge from '@/components/ToastBridge';
import { theme } from '@/libs/ui/theme';

import AppRouter from './routes/AppRouter';

dayjs.locale('zh-tw');

const queryClient = new QueryClient();

function App() {
    return (
        // layer：Ant Design 的樣式放在 CSS 的 antd 層，Tailwind 的排版 class（間距、寬度）才蓋得過去
        <StyleProvider layer>
            {/* 按鈕兩個中文字時不要自動插空白（「登入」不要變「登 入」） */}
            <ConfigProvider locale={zhTW} theme={theme} button={{ autoInsertSpace: false }}>
                <AntApp>
                    <ToastBridge />
                    <BrowserRouter>
                        <QueryClientProvider client={queryClient}>
                            <AppRouter />
                            <ReactQueryDevtools initialIsOpen={false} />
                        </QueryClientProvider>
                    </BrowserRouter>
                </AntApp>
            </ConfigProvider>
        </StyleProvider>
    );
}

export default App;
