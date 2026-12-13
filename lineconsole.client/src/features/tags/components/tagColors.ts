import type { TagColor } from '../api/tagsAPI';

/** 選顏色用的圓點 */
export const SWATCH: Record<TagColor, string> = {
    gray: 'bg-gray-400',
    red: 'bg-red-500',
    orange: 'bg-orange-500',
    amber: 'bg-amber-400',
    green: 'bg-green-500',
    teal: 'bg-teal-500',
    blue: 'bg-blue-500',
    indigo: 'bg-indigo-500',
    purple: 'bg-purple-500',
    pink: 'bg-pink-500',
};

export const COLOR_NAMES: Record<TagColor, string> = {
    gray: '灰',
    red: '紅',
    orange: '橘',
    amber: '黃',
    green: '綠',
    teal: '青',
    blue: '藍',
    indigo: '靛',
    purple: '紫',
    pink: '粉紅',
};
