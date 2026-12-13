import * as yup from 'yup';

/** 只接受站內路徑，避免 next=https://壞網站 把人導走 */
export const safeNext = (next: string | null) => (next && next.startsWith('/') && !next.startsWith('//') ? next : '/dashboard');

/** 密碼規則（跟後端一樣）：至少 8 個字元、要有數字 */
export const passwordRule = yup
    .string()
    .min(8, '密碼至少 8 個字元')
    .matches(/\d/, '密碼至少要有一個數字')
    .required('請輸入密碼');
