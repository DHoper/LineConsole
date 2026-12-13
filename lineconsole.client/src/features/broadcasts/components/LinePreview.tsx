import { ImageIcon } from 'lucide-react';

import { imageSrc, type MessageItem } from '../api/broadcastsAPI';

/**
 * 模擬好友在 LINE 聊天室看到的樣子（大概的樣子，實際字型、寬度以手機為準）。
 * 還沒寫完的訊息也照樣顯示，空的地方用淡色提示。
 */
export default function LinePreview({ accountName, messages }: { accountName: string; messages: MessageItem[] }) {
    return (
        <div className="mx-auto w-full max-w-[340px] rounded-[2rem] bg-[#1f2329] p-2 shadow-lg" aria-label="LINE 預覽">
            <div className="overflow-hidden rounded-[1.5rem]">
                <div className="bg-[#2f3a4d] text-white">
                    <div className="flex justify-center pt-1.5">
                        <div className="h-1.5 w-16 rounded-full bg-white/25" />
                    </div>
                    <div className="flex items-center gap-2 px-4 pb-2.5 pt-1.5 text-sm font-medium">
                        <span className="text-white/70">‹</span>
                        <span className="truncate">{accountName}</span>
                    </div>
                </div>
                <div className="bg-[#8cabd9] dark:bg-[#3b4f6e] p-3 space-y-2 min-h-80 max-h-[70vh] overflow-y-auto">
                    {messages.length === 0 && <p className="text-center text-xs text-white/80 py-10">還沒有訊息內容</p>}
                    {messages.map((m, i) => (
                        <div key={i} className="flex items-start gap-2">
                            {i === 0 ? (
                                <div className="h-8 w-8 shrink-0 rounded-full bg-white/90 flex items-center justify-center text-xs font-bold text-[#06c755]">
                                    {accountName.slice(0, 1)}
                                </div>
                            ) : (
                                <div className="w-8 shrink-0" />
                            )}
                            <div className="min-w-0">
                                {i === 0 && <p className="text-[11px] text-white/90 mb-0.5">{accountName}</p>}
                                <Bubble m={m} />
                            </div>
                        </div>
                    ))}
                </div>
                <div className="flex items-center gap-2 bg-white dark:bg-[#1f2329] px-3 py-2">
                    <div className="h-7 flex-1 rounded-full bg-black/5 dark:bg-white/10" />
                    <div className="h-5 w-5 rounded-full bg-black/10 dark:bg-white/15" />
                </div>
            </div>
        </div>
    );
}

function Bubble({ m }: { m: MessageItem }) {
    if (m.type === 'text') {
        const text = m.text?.trim();
        return (
            <div className="bg-white text-[#111] rounded-2xl rounded-tl-sm px-3 py-2 text-sm max-w-60 shadow-sm whitespace-pre-wrap break-words">
                {text || <span className="text-gray-400">（文字還沒填）</span>}
            </div>
        );
    }
    if (m.type === 'image') {
        return m.imageId ? (
            <img src={imageSrc(m.imageId)} alt="圖片訊息" className="rounded-2xl max-w-52 max-h-72 object-cover bg-white" />
        ) : (
            <div className="w-52 h-36 rounded-2xl bg-white/70 flex flex-col items-center justify-center text-gray-500 text-xs gap-1">
                <ImageIcon className="h-6 w-6" />
                還沒上傳圖片
            </div>
        );
    }
    return (
        <div className="bg-white text-[#111] rounded-2xl overflow-hidden w-60">
            {m.imageId && <img src={imageSrc(m.imageId)} alt="卡片圖片" className="w-full aspect-[1.51/1] object-cover" />}
            <div className="px-4 pt-3 pb-2 space-y-1">
                {m.title?.trim() && <p className="font-bold text-[15px] leading-snug break-words">{m.title}</p>}
                <p className="text-[13px] text-gray-600 whitespace-pre-wrap break-words">{m.text?.trim() || <span className="text-gray-400">（說明還沒填）</span>}</p>
            </div>
            <div className="divide-y border-t">
                {m.buttons.map((b, j) => (
                    <div key={j} className="text-center text-[#2b6cd8] text-sm py-2.5 truncate px-2">
                        {b.label.trim() || <span className="text-gray-400">按鈕</span>}
                    </div>
                ))}
            </div>
        </div>
    );
}
