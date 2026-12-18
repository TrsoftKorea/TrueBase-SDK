import type { ComponentType } from 'react'
import {
  Database, FilePen, Trophy, Settings, Users, ReceiptText, ShoppingBag, Package, Ticket,
  MessageSquare, Send, Inbox, Tags, CalendarClock, ScrollText,
  Swords, Medal, Server, ClipboardList, ShieldBan, ShieldAlert, Flag,
  UserRound, MessagesSquare, Mail, Gift, Crown, Settings2, Gauge,
  Timer, BarChart3, Headset, Activity,
} from 'lucide-react'

export type Icon = ComponentType<{ className?: string }>
export type NavItem = { to: string; label: string; icon: Icon; end?: boolean }
export type NavGroup = { label: string; icon: Icon; items: NavItem[] }

// 사이드바(Layout)와 설정 › 일반 › 메뉴가 함께 쓴다. 숨긴 메뉴는 주소(to)로 저장하므로 주소를 바꾸면 숨김이 풀린다.
// 주소는 install.sql ts_admin_console_menus_update 가 받는 모양(영문 소문자·숫자·/_-, 60자)이어야 한다.

export const STATS_ITEM: NavItem = { to: '/stats', label: '통계', icon: BarChart3 }
export const SUPPORT_ITEM: NavItem = { to: '/support', label: '고객센터', icon: Headset }

// 운영자가 하러 온 일로 묶는다. 대시보드·통계는 묶음 밖에 둔다.
export const NAV_SECTIONS: NavGroup[] = [
  {
    label: '플레이어',
    icon: UserRound,
    items: [
      { to: '/players', label: '플레이어 목록', icon: Users },
      { to: '/player-data', label: '플레이어 데이터', icon: FilePen },
      { to: '/data-logs', label: '데이터 로그', icon: ScrollText },
    ],
  },
  {
    label: '커뮤니티',
    icon: MessagesSquare,
    items: [
      { to: '/chat', label: '채팅 관리', icon: MessageSquare },
      { to: '/reports', label: '신고', icon: Flag },
      { to: '/banned-words', label: '금칙어', icon: ShieldBan },
    ],
  },
  {
    label: '우편',
    icon: Mail,
    items: [
      { to: '/mails/send', label: '우편 발송', icon: Send },
      { to: '/mails/records', label: '우편 내역', icon: Inbox },
      { to: '/mails/schedules', label: '예약 목록', icon: CalendarClock },
      { to: '/mails/categories', label: '우편 설정', icon: Tags },
    ],
  },
  {
    label: '결제·보상',
    icon: Gift,
    items: [
      { to: '/purchases', label: '구매 내역', icon: ReceiptText },
      { to: '/purchase-products', label: '결제 상품', icon: ShoppingBag },
      { to: '/coupons', label: '쿠폰', icon: Ticket },
      { to: '/items', label: '아이템 카탈로그', icon: Package },
    ],
  },
  {
    label: '매치·랭킹',
    icon: Crown,
    items: [
      { to: '/leaderboard', label: '리더보드', icon: Trophy },
      { to: '/lobbies', label: '매치 로비', icon: Swords },
      { to: '/match-rewards', label: '매치 기록', icon: Medal },
    ],
  },
  {
    label: '게임 설정',
    icon: Settings2,
    items: [
      { to: '/remote-config', label: '원격 설정', icon: Settings },
      { to: '/player-data-fields', label: '데이터 필드', icon: Database },
      { to: '/servers', label: '게임 서버', icon: Server },
    ],
  },
  {
    label: '모니터링',
    icon: Gauge,
    items: [
      { to: '/server', label: '서버 상태', icon: Activity },
      { to: '/security', label: '보안', icon: ShieldAlert },
      { to: '/jobs', label: '자동 작업', icon: Timer },
      { to: '/audit', label: '운영 기록', icon: ClipboardList },
    ],
  },
]

/** 묶음 밖에 홀로 놓인 메뉴 가운데 숨길 수 있는 것. 대시보드·설정·변경 관리 등 나머지는 늘 보인다. */
export const SINGLE_ITEMS: NavItem[] = [STATS_ITEM, SUPPORT_ITEM]

/** 주소 → 메뉴 이름. 숨길 수 있는 메뉴 전부다. */
export const HIDEABLE_MENUS: Record<string, string> = Object.fromEntries(
  [...SINGLE_ITEMS, ...NAV_SECTIONS.flatMap((s) => s.items)].map((it) => [it.to, it.label]),
)
