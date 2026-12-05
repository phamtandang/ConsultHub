function getAntiForgeryToken() {
    const formToken = document.querySelector('#global-antiforgery-form input[name="__RequestVerificationToken"]');
    if (formToken) return formToken.value;
    const anyToken = document.querySelector('input[name="__RequestVerificationToken"]');
    return anyToken ? anyToken.value : '';
}

function debounce(fn, delay) {
    let timer;
    return function (...args) {
        clearTimeout(timer);
        timer = setTimeout(() => fn.apply(this, args), delay);
    };
}

// 1. AJAX Expert Filtering + Pagination
document.addEventListener('DOMContentLoaded', () => {
    const expertFilterForm = document.getElementById('expert-filter-form');
    const expertResults = document.getElementById('expert-results-container');

    if (expertFilterForm && expertResults) {
        const loadExperts = async (page = 1) => {
            const params = new URLSearchParams(new FormData(expertFilterForm));
            params.set('page', page);
            expertResults.style.opacity = '0.6';
            try {
                const res = await fetch(`/Experts/Filter?${params.toString()}`);
                if (res.ok) {
                    expertResults.innerHTML = await res.text();
                }
            } finally {
                expertResults.style.opacity = '1';
            }
        };

        expertFilterForm.addEventListener('submit', (e) => {
            e.preventDefault();
            loadExperts(1);
        });

        expertFilterForm.querySelectorAll('select').forEach(sel => {
            sel.addEventListener('change', () => loadExperts(1));
        });

        const searchInput = expertFilterForm.querySelector('input[name="search"]');
        if (searchInput) {
            searchInput.addEventListener('input', debounce(() => loadExperts(1), 350));
        }

        expertResults.addEventListener('click', (e) => {
            const pageLink = e.target.closest('a[data-page]');
            if (pageLink) {
                e.preventDefault();
                loadExperts(pageLink.getAttribute('data-page'));
            }
        });
    }

    // 2. AJAX Community Filtering + Pagination
    const communityFilterForm = document.getElementById('community-filter-form');
    const communityResults = document.getElementById('community-results-container');

    if (communityFilterForm && communityResults) {
        const loadQuestions = async (page = 1) => {
            const params = new URLSearchParams(new FormData(communityFilterForm));
            params.set('page', page);
            communityResults.style.opacity = '0.6';
            try {
                const res = await fetch(`/Community/Filter?${params.toString()}`);
                if (res.ok) {
                    communityResults.innerHTML = await res.text();
                }
            } finally {
                communityResults.style.opacity = '1';
            }
        };

        communityFilterForm.addEventListener('submit', (e) => {
            e.preventDefault();
            loadQuestions(1);
        });

        communityFilterForm.querySelectorAll('select').forEach(sel => {
            sel.addEventListener('change', () => loadQuestions(1));
        });

        const qSearch = communityFilterForm.querySelector('input[name="search"]');
        if (qSearch) {
            qSearch.addEventListener('input', debounce(() => loadQuestions(1), 350));
        }

        communityResults.addEventListener('click', (e) => {
            const pageLink = e.target.closest('a[data-page]');
            if (pageLink) {
                e.preventDefault();
                loadQuestions(pageLink.getAttribute('data-page'));
            }
        });
    }

    // 3. Global Multi-Room Notifications & Real-Time SignalR 1-1 Consultation Chat
    const isAuthenticated = document.body?.getAttribute('data-authenticated') === 'true';
    const navBadgeEl = document.getElementById('nav-chat-unread-badge');
    const bellBadgeEl = document.getElementById('bell-unread-badge');
    const bellWaitingEl = document.getElementById('bell-waiting-pill');
    const bellListEl = document.getElementById('notification-bell-list');
    const toastContainerEl = document.getElementById('realtime-toast-container');
    const inboxListEl = document.getElementById('consultation-inbox-list');
    const inboxTotalUnreadEl = document.getElementById('inbox-total-unread');
    const inboxLiveBannerEl = document.getElementById('inbox-live-banner');
    const switcherListEl = document.getElementById('room-switcher-list');
    const expertDashRootEl = document.getElementById('expert-dashboard-root');

    const renderExpertDashboard = (vm, highlightSessionId = null) => {
        if (!expertDashRootEl || !vm) return;

        expertDashRootEl.setAttribute('data-week-start', vm.weekStartIso || '');

        const todayRemEl = document.getElementById('kpi-today-remaining');
        const todaySubEl = document.getElementById('kpi-today-sub');
        const last7El = document.getElementById('kpi-last7-consulted');
        const last7SubEl = document.getElementById('kpi-last7-sub');
        const allEl = document.getElementById('kpi-alltime-consulted');
        const allSubEl = document.getElementById('kpi-alltime-sub');
        const rangeEl = document.getElementById('cal-week-range');
        const prevBtn = document.getElementById('cal-prev-week-btn');
        const thisBtn = document.getElementById('cal-this-week-btn');
        const nextBtn = document.getElementById('cal-next-week-btn');
        const gridEl = document.getElementById('outlook-week-grid');

        if (todayRemEl) todayRemEl.textContent = String(vm.todayRemainingCount ?? 0);
        if (todaySubEl) todaySubEl.textContent = `${vm.todayTotalCount ?? 0} lịch đặt hôm nay • ${vm.todayUrgentCount ?? 0} khẩn cấp`;
        if (last7El) last7El.textContent = String(vm.last7DaysConsultedCount ?? 0);
        if (last7SubEl) last7SubEl.textContent = `${vm.thisWeekScheduledCount ?? 0} lịch trong tuần đang xem`;
        if (allEl) allEl.textContent = String(vm.totalConsultedAllTime ?? 0);
        if (allSubEl) {
            const rating = Number(vm.ratingAverage ?? 0).toFixed(1);
            allSubEl.textContent = `${vm.completedAllTime ?? 0} hoàn thành • ${vm.inProgressAllTime ?? 0} đang chạy • ★ ${rating} (${vm.totalReviews ?? 0})`;
        }
        if (rangeEl) rangeEl.textContent = vm.weekRangeLabel || '';

        if (prevBtn && vm.prevWeekStartIso) {
            prevBtn.setAttribute('data-week-target', vm.prevWeekStartIso);
            prevBtn.setAttribute('href', `/Consultations/Dashboard?weekStart=${encodeURIComponent(vm.prevWeekStartIso)}`);
        }
        if (thisBtn && vm.currentWeekStartIso) {
            thisBtn.setAttribute('data-week-target', vm.currentWeekStartIso);
            thisBtn.setAttribute('href', `/Consultations/Dashboard?weekStart=${encodeURIComponent(vm.currentWeekStartIso)}`);
        }
        if (nextBtn && vm.nextWeekStartIso) {
            nextBtn.setAttribute('data-week-target', vm.nextWeekStartIso);
            nextBtn.setAttribute('href', `/Consultations/Dashboard?weekStart=${encodeURIComponent(vm.nextWeekStartIso)}`);
        }

        if (!gridEl) return;
        gridEl.replaceChildren();

        (vm.days || []).forEach(day => {
            const col = document.createElement('div');
            col.className = `outlook-day-col ${day.isToday ? 'outlook-day-today' : ''}`;
            col.setAttribute('data-date-iso', day.dateIso || '');

            const header = document.createElement('div');
            header.className = 'outlook-day-header d-flex justify-content-between align-items-center';

            const left = document.createElement('div');
            const nameEl = document.createElement('div');
            nameEl.className = `small fw-semibold ${day.isToday ? 'text-primary' : 'text-muted'}`;
            nameEl.textContent = day.dayName || '';

            const dateLine = document.createElement('div');
            dateLine.className = 'd-flex align-items-center gap-1';

            const numEl = document.createElement('span');
            numEl.className = `outlook-day-num ${day.isToday ? 'outlook-day-num-today' : ''}`;
            numEl.textContent = String(day.dayNumber ?? '');

            const monthEl = document.createElement('span');
            monthEl.className = 'small text-muted';
            monthEl.textContent = (day.monthLabel || '').slice(2);

            dateLine.appendChild(numEl);
            dateLine.appendChild(monthEl);
            left.appendChild(nameEl);
            left.appendChild(dateLine);
            header.appendChild(left);

            const events = day.events || [];
            if (events.length > 0) {
                const countBadge = document.createElement('span');
                countBadge.className = 'badge rounded-pill bg-primary bg-opacity-10 text-primary border border-primary-subtle';
                countBadge.textContent = String(events.length);
                header.appendChild(countBadge);
            }

            const body = document.createElement('div');
            body.className = 'outlook-day-body';

            if (events.length === 0) {
                const empty = document.createElement('div');
                empty.className = 'outlook-day-empty small text-muted text-center py-4';
                empty.textContent = 'Trống';
                body.appendChild(empty);
            } else {
                events.forEach(ev => {
                    const statusCls = ev.status === 'Pending'
                        ? 'cal-event-pending'
                        : (ev.status === 'InProgress'
                            ? 'cal-event-inprogress'
                            : (ev.status === 'Completed' ? 'cal-event-completed' : 'cal-event-cancelled'));

                    const card = document.createElement('a');
                    card.href = `/Consultations/Details/${ev.id}`;
                    card.setAttribute('data-session-id', String(ev.id));
                    card.className = `cal-event ${statusCls} text-decoration-none${highlightSessionId === ev.id ? ' cal-event-flash' : ''}`;

                    const top = document.createElement('div');
                    top.className = 'd-flex justify-content-between align-items-center gap-1 mb-1';

                    const timeSpan = document.createElement('span');
                    timeSpan.className = 'fw-bold text-dark';
                    timeSpan.style.fontSize = '0.78rem';
                    timeSpan.textContent = ev.localTimeLabel || '';
                    top.appendChild(timeSpan);

                    const pills = document.createElement('div');
                    pills.className = 'd-flex align-items-center gap-1';
                    if (ev.isUrgent) {
                        const urg = document.createElement('span');
                        urg.className = 'badge bg-danger';
                        urg.style.fontSize = '0.65rem';
                        urg.textContent = 'Khẩn';
                        pills.appendChild(urg);
                    }
                    if ((ev.unreadCount || 0) > 0) {
                        const unr = document.createElement('span');
                        unr.className = 'badge rounded-pill bg-danger';
                        unr.style.fontSize = '0.65rem';
                        unr.textContent = String(ev.unreadCount);
                        pills.appendChild(unr);
                    }
                    top.appendChild(pills);

                    const subjEl = document.createElement('div');
                    subjEl.className = 'fw-semibold text-dark text-truncate';
                    subjEl.style.fontSize = '0.8rem';
                    subjEl.title = ev.subject || '';
                    subjEl.textContent = ev.subject || '';

                    const metaEl = document.createElement('div');
                    metaEl.className = 'text-muted text-truncate';
                    metaEl.style.fontSize = '0.74rem';
                    metaEl.textContent = `${ev.clientName || ''} • ${ev.code || ''}`;

                    card.appendChild(top);
                    card.appendChild(subjEl);
                    card.appendChild(metaEl);
                    body.appendChild(card);
                });
            }

            col.appendChild(header);
            col.appendChild(body);
            gridEl.appendChild(col);
        });
    };

    const refreshExpertDashboard = async (weekStartIso = null, highlightSessionId = null) => {
        if (!expertDashRootEl) return;
        const targetWeek = weekStartIso || expertDashRootEl.getAttribute('data-week-start') || '';
        try {
            const url = targetWeek
                ? `/Consultations/DashboardData?weekStart=${encodeURIComponent(targetWeek)}`
                : '/Consultations/DashboardData';
            const res = await fetch(url);
            if (!res.ok) return;
            const vm = await res.json();
            renderExpertDashboard(vm, highlightSessionId);
        } catch {
            // Keep UI stable on transient network failure
        }
    };

    if (expertDashRootEl) {
        ['cal-prev-week-btn', 'cal-this-week-btn', 'cal-next-week-btn'].forEach(btnId => {
            const btn = document.getElementById(btnId);
            if (!btn) return;
            btn.addEventListener('click', (e) => {
                e.preventDefault();
                const targetWeek = btn.getAttribute('data-week-target');
                if (targetWeek) {
                    refreshExpertDashboard(targetWeek);
                    if (window.history && typeof window.history.replaceState === 'function') {
                        window.history.replaceState(null, '', `/Consultations/Dashboard?weekStart=${encodeURIComponent(targetWeek)}`);
                    }
                }
            });
        });

        const manualRefreshBtn = document.getElementById('expert-dashboard-refresh-btn');
        if (manualRefreshBtn) {
            manualRefreshBtn.addEventListener('click', () => refreshExpertDashboard());
        }
    }

    const chatRoom = document.getElementById('consultation-room');
    const chatForm = document.getElementById('consultation-message-form');
    const chatContainer = document.getElementById('consultation-messages-container');
    const chatRefreshBtn = document.getElementById('refresh-messages-btn');
    const loadOlderBtn = document.getElementById('load-older-messages-btn');
    const loadMoreWrap = document.getElementById('chat-load-more-wrap');
    const connStatusEl = document.getElementById('chat-connection-status');
    const presenceEl = document.getElementById('chat-presence-status');
    const latencyEl = document.getElementById('chat-latency-badge');
    const typingEl = document.getElementById('chat-typing-indicator');
    const typingTextEl = document.getElementById('chat-typing-text');
    const statusBadgeEl = document.getElementById('session-status-badge');

    const activeSessionId = chatRoom ? parseInt(chatRoom.getAttribute('data-session-id'), 10) : null;

    const formatTime = (isoUtc) => {
        const d = isoUtc ? new Date(isoUtc) : new Date();
        const dd = String(d.getDate()).padStart(2, '0');
        const mm = String(d.getMonth() + 1).padStart(2, '0');
        const hh = String(d.getHours()).padStart(2, '0');
        const mi = String(d.getMinutes()).padStart(2, '0');
        return `${dd}/${mm} ${hh}:${mi}`;
    };

    const setCounterBadge = (el, count) => {
        if (!el) return;
        const n = Number(count) || 0;
        if (n > 0) {
            el.textContent = n > 99 ? '99+' : String(n);
            el.classList.remove('d-none');
        } else {
            el.textContent = '0';
            el.classList.add('d-none');
        }
    };

    const renderBellSummary = (summary) => {
        if (!summary) return;
        setCounterBadge(navBadgeEl, summary.totalUnreadMessages);
        setCounterBadge(bellBadgeEl, summary.totalUnreadMessages);
        if (inboxTotalUnreadEl) {
            inboxTotalUnreadEl.textContent = String(summary.totalUnreadMessages || 0);
        }

        if (bellWaitingEl) {
            const waiting = Number(summary.waitingRoomCount) || 0;
            if (waiting > 0) {
                bellWaitingEl.textContent = `${waiting} đang chờ`;
                bellWaitingEl.classList.remove('d-none');
            } else {
                bellWaitingEl.classList.add('d-none');
            }
        }

        if (!bellListEl) return;
        bellListEl.replaceChildren();
        const items = summary.items || [];
        if (items.length === 0) {
            const empty = document.createElement('div');
            empty.className = 'p-3 text-center text-muted small';
            empty.textContent = 'Không có tin nhắn chưa đọc hoặc phòng đang chờ.';
            bellListEl.appendChild(empty);
            return;
        }

        const unreadById = new Map();
        items.forEach(item => {
            unreadById.set(item.sessionId, item.unreadCount || 0);

            const link = document.createElement('a');
            link.href = `/Consultations/Details/${item.sessionId}`;
            link.className = `notification-bell-item ${item.unreadCount > 0 ? 'notification-bell-item-unread' : ''}`;

            const top = document.createElement('div');
            top.className = 'd-flex justify-content-between align-items-center gap-2 mb-1';

            const left = document.createElement('div');
            left.className = 'd-flex align-items-center gap-1 min-w-0';

            const nameSpan = document.createElement('span');
            nameSpan.className = 'small fw-bold text-dark text-truncate';
            nameSpan.textContent = item.counterpartyName || item.sessionCode;
            left.appendChild(nameSpan);

            const codeBadge = document.createElement('span');
            codeBadge.className = 'badge bg-light text-primary border';
            codeBadge.style.fontSize = '0.68rem';
            codeBadge.textContent = item.sessionCode;
            left.appendChild(codeBadge);

            const right = document.createElement('div');
            right.className = 'd-flex align-items-center gap-1 flex-shrink-0';
            if (item.status === 'Pending') {
                const waitBadge = document.createElement('span');
                waitBadge.className = 'badge bg-warning text-dark';
                waitBadge.style.fontSize = '0.68rem';
                waitBadge.textContent = 'Chờ';
                right.appendChild(waitBadge);
            }
            if (item.unreadCount > 0) {
                const uBadge = document.createElement('span');
                uBadge.className = 'badge rounded-pill bg-danger';
                uBadge.textContent = String(item.unreadCount);
                right.appendChild(uBadge);
            }

            top.appendChild(left);
            top.appendChild(right);

            const subjectEl = document.createElement('div');
            subjectEl.className = 'small text-dark text-truncate';
            subjectEl.textContent = item.subject || '';

            const previewEl = document.createElement('div');
            previewEl.className = 'small text-muted text-truncate';
            previewEl.textContent = item.lastMessagePreview
                ? `${item.lastSenderName ? item.lastSenderName + ': ' : ''}${item.lastMessagePreview}`
                : 'Phòng đang chờ xác nhận';

            link.appendChild(top);
            link.appendChild(subjectEl);
            link.appendChild(previewEl);
            bellListEl.appendChild(link);
        });

        // Clear zeroed unread badges inside visible inbox / switcher lists
        [inboxListEl, switcherListEl].forEach(container => {
            if (!container) return;
            container.querySelectorAll('[data-session-id]').forEach(row => {
                const sid = parseInt(row.getAttribute('data-session-id'), 10);
                if (!unreadById.has(sid) || unreadById.get(sid) === 0) {
                    const badge = row.querySelector('[data-role="unread-badge"]');
                    if (badge && !badge.classList.contains('d-none')) {
                        badge.classList.add('d-none');
                        row.classList.remove('room-row-unread');
                    }
                }
            });
        });
    };

    const loadUnreadSummary = async () => {
        if (!isAuthenticated) return;
        try {
            const res = await fetch('/Consultations/UnreadSummary');
            if (res.ok) {
                const summary = await res.json();
                renderBellSummary(summary);
            }
        } catch {
            // Keep UI quiet on transient network error
        }
    };

    const showCrossRoomToast = (evt) => {
        if (!toastContainerEl || !evt) return;

        const toast = document.createElement('div');
        toast.className = 'toast show bg-white shadow border-0 realtime-toast-card mb-2';
        toast.setAttribute('role', 'alert');

        const header = document.createElement('div');
        header.className = 'toast-header py-2';

        const icon = document.createElement('i');
        const isNewBooking = evt.eventType === 'NewSession';
        icon.className = isNewBooking
            ? 'bi bi-calendar-plus-fill text-warning me-2'
            : 'bi bi-chat-dots-fill text-primary me-2';
        header.appendChild(icon);

        const title = document.createElement('strong');
        title.className = 'me-auto small';
        title.textContent = isNewBooking
            ? `Lịch tư vấn mới${evt.isUrgent ? ' (KHẨN)' : ''} • ${evt.sessionCode}`
            : `Tin nhắn mới • ${evt.sessionCode}`;
        header.appendChild(title);

        const time = document.createElement('small');
        time.className = 'text-muted';
        time.textContent = formatTime(evt.sentAtUtc);
        header.appendChild(time);

        const closeBtn = document.createElement('button');
        closeBtn.type = 'button';
        closeBtn.className = 'btn-close ms-2';
        closeBtn.setAttribute('aria-label', 'Đóng');
        closeBtn.addEventListener('click', (e) => {
            e.stopPropagation();
            toast.remove();
        });
        header.appendChild(closeBtn);

        const body = document.createElement('a');
        body.href = `/Consultations/Details/${evt.sessionId}`;
        body.className = 'toast-body d-block text-decoration-none text-dark py-2';

        const senderLine = document.createElement('div');
        senderLine.className = 'small fw-semibold';
        senderLine.textContent = `${evt.senderName}: ${evt.subject}`;

        const msgLine = document.createElement('div');
        msgLine.className = 'small text-muted text-truncate';
        msgLine.textContent = evt.preview || 'Bấm để mở phòng tư vấn';

        body.appendChild(senderLine);
        body.appendChild(msgLine);

        toast.appendChild(header);
        toast.appendChild(body);
        toastContainerEl.appendChild(toast);

        setTimeout(() => {
            toast.remove();
        }, 6000);
    };

    const updateRoomListsFromNotification = (evt) => {
        if (!evt) return;

        if (inboxListEl) {
            const row = inboxListEl.querySelector(`.room-row[data-session-id="${evt.sessionId}"]`);
            if (row) {
                const previewEl = row.querySelector('[data-role="preview"]');
                const timeEl = row.querySelector('[data-role="time"]');
                const badgeEl = row.querySelector('[data-role="unread-badge"]');
                if (previewEl) previewEl.textContent = `${evt.senderName}: ${evt.preview}`;
                if (timeEl) timeEl.textContent = formatTime(evt.sentAtUtc);
                if (badgeEl) {
                    const cnt = Number(evt.roomUnreadCount) || 1;
                    badgeEl.textContent = `${cnt} mới`;
                    badgeEl.classList.remove('d-none');
                }
                row.classList.add('room-row-unread');
                inboxListEl.prepend(row);
            } else if (inboxLiveBannerEl) {
                const msgSpan = inboxLiveBannerEl.querySelector('span');
                if (msgSpan) {
                    msgSpan.textContent = `Có lịch tư vấn mới (${evt.sessionCode}) từ ${evt.senderName}: "${evt.subject}".`;
                }
                inboxLiveBannerEl.classList.remove('d-none');
                inboxLiveBannerEl.classList.add('d-flex');
            }
        }

        if (switcherListEl) {
            const item = switcherListEl.querySelector(`.room-switcher-item[data-session-id="${evt.sessionId}"]`);
            if (item) {
                const previewEl = item.querySelector('[data-role="preview"]');
                const badgeEl = item.querySelector('[data-role="unread-badge"]');
                if (previewEl) previewEl.textContent = `${evt.senderName}: ${evt.preview}`;
                if (badgeEl && activeSessionId !== evt.sessionId) {
                    const cnt = Number(evt.roomUnreadCount) || 1;
                    badgeEl.textContent = String(cnt);
                    badgeEl.classList.remove('d-none');
                }
            }
        }
    };

    let sharedHubConnection = null;
    if (isAuthenticated && window.signalR) {
        loadUnreadSummary();

        sharedHubConnection = new signalR.HubConnectionBuilder()
            .withUrl('/hubs/consultation')
            .withAutomaticReconnect([0, 1000, 3000, 5000])
            .build();

        sharedHubConnection.on('ReceiveRoomNotification', (evt) => {
            if (!evt) return;
            setCounterBadge(navBadgeEl, evt.totalUnreadMessages);
            setCounterBadge(bellBadgeEl, evt.totalUnreadMessages);
            updateRoomListsFromNotification(evt);
            loadUnreadSummary();
            refreshExpertDashboard(null, evt.sessionId);

            if (activeSessionId !== evt.sessionId) {
                showCrossRoomToast(evt);
            }
        });

        sharedHubConnection.on('UnreadSummaryUpdated', (summary) => {
            renderBellSummary(summary);
            refreshExpertDashboard();
        });
    } else if (isAuthenticated) {
        loadUnreadSummary();
    }

    if (chatRoom && chatContainer) {
        const sessionId = activeSessionId;
        const currentUserId = chatRoom.getAttribute('data-current-user-id') || '';
        const currentUserName = chatRoom.getAttribute('data-current-user-name') || 'Bạn';
        const isCancelled = chatRoom.getAttribute('data-is-cancelled') === 'true';

        let hubConnection = sharedHubConnection;
        let isSignalRReady = false;
        let typingActive = false;
        let typingResetTimer = null;
        let remoteTypingClearTimer = null;

        const generateClientId = () => {
            if (window.crypto && typeof window.crypto.randomUUID === 'function') {
                return window.crypto.randomUUID();
            }
            return `msg-${Date.now()}-${Math.random().toString(16).slice(2, 10)}`;
        };

        const ensureListWrapper = () => {
            const emptyPlaceholder = document.getElementById('chat-empty-placeholder');
            if (emptyPlaceholder) emptyPlaceholder.remove();

            let list = document.getElementById('chat-messages-list');
            if (!list) {
                list = document.createElement('div');
                list.id = 'chat-messages-list';
                list.className = 'd-flex flex-column gap-3';
                chatContainer.appendChild(list);
            }
            return list;
        };

        const buildMessageElement = (msg, isPending = false) => {
            const isMine = msg.senderId === currentUserId;
            const row = document.createElement('div');
            row.className = `d-flex flex-column ${isMine ? 'align-items-end' : 'align-items-start'} chat-message-row`;
            if (msg.id) row.setAttribute('data-message-id', String(msg.id));
            if (msg.clientMessageId) row.setAttribute('data-client-id', msg.clientMessageId);
            row.setAttribute('data-sender-id', msg.senderId);

            const meta = document.createElement('div');
            meta.className = 'small text-muted mb-1 msg-meta';

            const nameEl = document.createElement('strong');
            nameEl.textContent = msg.senderName || currentUserName;
            meta.appendChild(nameEl);
            meta.appendChild(document.createTextNode(` • ${formatTime(msg.sentAtUtc)}`));

            if (isMine) {
                const readEl = document.createElement('span');
                readEl.className = `msg-read-status ms-1 ${msg.isRead ? 'text-primary fw-semibold' : 'text-muted'}`;
                readEl.textContent = isPending ? '⏳ Đang gửi...' : (msg.isRead ? '✓✓ Đã xem' : '✓ Đã gửi');
                meta.appendChild(readEl);
            }

            const bubble = document.createElement('div');
            bubble.className = `chat-bubble ${isMine ? 'chat-bubble-self' : 'chat-bubble-other'} shadow-sm${isPending ? ' chat-bubble-pending' : ''}`;

            const contentEl = document.createElement('div');
            contentEl.className = 'small chat-bubble-content';
            contentEl.style.whiteSpace = 'pre-line';
            contentEl.textContent = msg.content;
            bubble.appendChild(contentEl);

            row.appendChild(meta);
            row.appendChild(bubble);
            return row;
        };

        const scrollToBottom = () => {
            chatContainer.scrollTop = chatContainer.scrollHeight;
        };

        const updateConnectionUi = (text, badgeClass) => {
            if (!connStatusEl) return;
            connStatusEl.className = `badge ${badgeClass}`;
            connStatusEl.textContent = text;
        };

        const updatePresenceUi = (onlineUsers) => {
            if (!presenceEl) return;
            const others = (onlineUsers || []).filter(u => u.userId !== currentUserId);
            if (others.length > 0) {
                presenceEl.className = 'badge bg-success bg-opacity-10 text-success border border-success-subtle';
                presenceEl.textContent = `● ${others.map(o => o.fullName).join(', ')} đang trực tuyến`;
            } else {
                presenceEl.className = 'badge bg-light text-muted border';
                presenceEl.textContent = '○ Đối phương ngoại tuyến';
            }
        };

        const upsertMessage = (msg, serverSaveMs = null, rttMs = null) => {
            const list = ensureListWrapper();

            // Reconcile optimistic bubble by clientMessageId if present
            if (msg.clientMessageId) {
                const existingOptimistic = list.querySelector(`.chat-message-row[data-client-id="${CSS.escape(msg.clientMessageId)}"]`);
                if (existingOptimistic) {
                    const updated = buildMessageElement(msg, false);
                    existingOptimistic.replaceWith(updated);
                    if (serverSaveMs != null && latencyEl) {
                        latencyEl.textContent = rttMs != null
                            ? `DB: ${serverSaveMs} ms • RTT: ${rttMs} ms`
                            : `DB: ${serverSaveMs} ms`;
                    }
                    return;
                }
            }

            // Skip if message ID already exists
            if (msg.id && list.querySelector(`.chat-message-row[data-message-id="${msg.id}"]`)) {
                return;
            }

            const el = buildMessageElement(msg, false);
            list.appendChild(el);
            scrollToBottom();

            // If incoming message from counterparty while room is open, mark as read via SignalR
            if (msg.senderId !== currentUserId && hubConnection && isSignalRReady) {
                hubConnection.invoke('MarkAsRead', sessionId).catch(() => {});
            }
        };

        const sendViaAjaxFallback = async (content, clientMessageId, contentInput) => {
            const body = new URLSearchParams({ sessionId, content, clientMessageId });
            const res = await fetch('/Consultations/SendMessage', {
                method: 'POST',
                headers: {
                    'Content-Type': 'application/x-www-form-urlencoded',
                    'RequestVerificationToken': getAntiForgeryToken()
                },
                body: body.toString()
            });

            if (res.ok) {
                chatContainer.innerHTML = await res.text();
                if (contentInput) contentInput.value = '';
                scrollToBottom();
            } else {
                const err = await res.text();
                alert(err || 'Không thể gửi tin nhắn.');
            }
        };

        scrollToBottom();

        // Bind room events onto the shared SignalR connection
        if (hubConnection && !isCancelled) {
            hubConnection.on('ReceiveMessage', (saveResult) => {
                if (!saveResult || !saveResult.message) return;
                upsertMessage(saveResult.message, saveResult.serverSaveMs, null);
                if (typingEl && saveResult.message.senderId !== currentUserId) {
                    typingEl.classList.add('d-none');
                }
            });

            hubConnection.on('PresenceUpdated', (onlineUsers) => {
                updatePresenceUi(onlineUsers);
            });

            hubConnection.on('UserTyping', (evt) => {
                if (!typingEl || !typingTextEl || !evt || evt.userId === currentUserId) return;
                if (evt.isTyping) {
                    typingTextEl.textContent = `${evt.fullName} đang nhập tin nhắn...`;
                    typingEl.classList.remove('d-none');
                    clearTimeout(remoteTypingClearTimer);
                    remoteTypingClearTimer = setTimeout(() => typingEl.classList.add('d-none'), 3000);
                } else {
                    typingEl.classList.add('d-none');
                }
            });

            hubConnection.on('MessagesRead', (evt) => {
                if (!evt || evt.readerUserId === currentUserId) return;
                chatContainer.querySelectorAll('.chat-message-row[data-sender-id] .msg-read-status').forEach(el => {
                    el.className = 'msg-read-status ms-1 text-primary fw-semibold';
                    el.textContent = '✓✓ Đã xem';
                });
            });

            hubConnection.on('SessionStatusChanged', (evt) => {
                if (!evt || !statusBadgeEl) return;
                const map = {
                    Pending: ['bg-warning text-dark', 'Chờ xác nhận'],
                    InProgress: ['bg-info text-dark', 'Đang tư vấn'],
                    Completed: ['bg-success', 'Hoàn thành'],
                    Cancelled: ['bg-secondary', 'Đã hủy']
                };
                const entry = map[evt.status];
                if (entry) {
                    statusBadgeEl.className = `badge ${entry[0]}`;
                    statusBadgeEl.textContent = entry[1];
                }
            });

            hubConnection.onreconnecting(() => {
                isSignalRReady = false;
                updateConnectionUi('Đang kết nối lại...', 'bg-warning text-dark');
            });

            hubConnection.onreconnected(async () => {
                try {
                    await hubConnection.invoke('JoinSession', sessionId);
                    isSignalRReady = true;
                    updateConnectionUi('Real-time (WebSocket)', 'bg-success');
                    loadUnreadSummary();
                } catch {
                    updateConnectionUi('Dự phòng AJAX', 'bg-secondary');
                }
            });

            hubConnection.onclose(() => {
                isSignalRReady = false;
                updateConnectionUi('Dự phòng AJAX', 'bg-secondary');
            });

            hubConnection.start()
                .then(async () => {
                    await hubConnection.invoke('JoinSession', sessionId);
                    isSignalRReady = true;
                    updateConnectionUi('Real-time (WebSocket)', 'bg-success');
                })
                .catch(() => {
                    isSignalRReady = false;
                    updateConnectionUi('Dự phòng AJAX', 'bg-secondary');
                });
        } else {
            if (isCancelled) {
                updateConnectionUi('Phiên đã hủy', 'bg-secondary');
            } else {
                updateConnectionUi('Dự phòng AJAX', 'bg-secondary');
            }
            if (sharedHubConnection) {
                sharedHubConnection.onreconnected(() => loadUnreadSummary());
                sharedHubConnection.start().catch(() => {});
            }
        }

        if (chatForm) {
            const contentInput = document.getElementById('chat-message-content');

            if (contentInput) {
                contentInput.addEventListener('input', () => {
                    if (!hubConnection || !isSignalRReady) return;
                    if (!typingActive) {
                        typingActive = true;
                        hubConnection.invoke('SendTyping', sessionId, true).catch(() => {});
                    }
                    clearTimeout(typingResetTimer);
                    typingResetTimer = setTimeout(() => {
                        typingActive = false;
                        if (hubConnection && isSignalRReady) {
                            hubConnection.invoke('SendTyping', sessionId, false).catch(() => {});
                        }
                    }, 1800);
                });
            }

            chatForm.addEventListener('submit', async (e) => {
                e.preventDefault();
                if (!contentInput) return;
                const content = contentInput.value.trim();
                if (!content) return;

                const clientMessageId = generateClientId();

                if (hubConnection && isSignalRReady) {
                    const list = ensureListWrapper();
                    const optimisticRow = buildMessageElement({
                        senderId: currentUserId,
                        senderName: currentUserName,
                        content,
                        sentAtUtc: new Date().toISOString(),
                        isRead: false,
                        clientMessageId
                    }, true);
                    list.appendChild(optimisticRow);
                    contentInput.value = '';
                    scrollToBottom();

                    if (typingActive) {
                        typingActive = false;
                        clearTimeout(typingResetTimer);
                        hubConnection.invoke('SendTyping', sessionId, false).catch(() => {});
                    }

                    const t0 = performance.now();
                    try {
                        const result = await hubConnection.invoke('SendMessage', sessionId, content, clientMessageId);
                        const rttMs = Math.round(performance.now() - t0);
                        if (result && result.message) {
                            upsertMessage(result.message, result.serverSaveMs, rttMs);
                        }
                    } catch (err) {
                        optimisticRow.remove();
                        alert(err?.message || 'Không thể gửi tin nhắn qua SignalR.');
                    }
                } else {
                    await sendViaAjaxFallback(content, clientMessageId, contentInput);
                }
            });
        }

        if (chatRefreshBtn) {
            chatRefreshBtn.addEventListener('click', async () => {
                const res = await fetch(`/Consultations/Messages/${sessionId}`);
                if (res.ok) {
                    chatContainer.innerHTML = await res.text();
                    scrollToBottom();
                }
            });
        }

        if (loadOlderBtn) {
            loadOlderBtn.addEventListener('click', async () => {
                const beforeId = loadOlderBtn.getAttribute('data-before-id');
                if (!beforeId) return;
                loadOlderBtn.disabled = true;
                try {
                    const res = await fetch(`/Consultations/History/${sessionId}?beforeId=${encodeURIComponent(beforeId)}&take=30`);
                    if (!res.ok) return;
                    const page = await res.json();
                    const list = ensureListWrapper();
                    const prevScrollHeight = chatContainer.scrollHeight;

                    const frag = document.createDocumentFragment();
                    (page.messages || []).forEach(m => {
                        if (!list.querySelector(`.chat-message-row[data-message-id="${m.id}"]`)) {
                            frag.appendChild(buildMessageElement(m, false));
                        }
                    });
                    list.prepend(frag);
                    chatContainer.scrollTop = chatContainer.scrollHeight - prevScrollHeight;

                    if (page.hasMore && page.nextBeforeId) {
                        loadOlderBtn.setAttribute('data-before-id', String(page.nextBeforeId));
                    } else if (loadMoreWrap) {
                        loadMoreWrap.classList.add('d-none');
                    }
                } finally {
                    loadOlderBtn.disabled = false;
                }
            });
        }
    } else if (sharedHubConnection) {
        sharedHubConnection.onreconnected(() => loadUnreadSummary());
        sharedHubConnection.start().catch(() => {});
    }

    // 4. AJAX Community Answer Post, Upvote, Accept
    const answerForm = document.getElementById('community-answer-form');
    const answerList = document.getElementById('community-answers-container');

    if (answerForm && answerList) {
        answerForm.addEventListener('submit', async (e) => {
            e.preventDefault();
            const questionId = answerForm.querySelector('input[name="questionId"]').value;
            const contentInput = document.getElementById('community-answer-content');
            const content = contentInput.value.trim();
            if (!content) return;

            const body = new URLSearchParams({ questionId, content });
            const res = await fetch('/Community/PostAnswer', {
                method: 'POST',
                headers: {
                    'Content-Type': 'application/x-www-form-urlencoded',
                    'RequestVerificationToken': getAntiForgeryToken()
                },
                body: body.toString()
            });

            if (res.ok) {
                answerList.innerHTML = await res.text();
                contentInput.value = '';
            } else {
                alert(await res.text() || 'Không thể gửi phản hồi.');
            }
        });
    }

    if (answerList) {
        answerList.addEventListener('click', async (e) => {
            const upvoteBtn = e.target.closest('.btn-upvote-answer');
            if (upvoteBtn) {
                const answerId = upvoteBtn.getAttribute('data-answer-id');
                const res = await fetch('/Community/UpvoteAnswer', {
                    method: 'POST',
                    headers: {
                        'Content-Type': 'application/x-www-form-urlencoded',
                        'RequestVerificationToken': getAntiForgeryToken()
                    },
                    body: new URLSearchParams({ answerId }).toString()
                });
                if (res.ok) {
                    const data = await res.json();
                    const countSpan = upvoteBtn.querySelector('.upvote-count');
                    if (countSpan) countSpan.textContent = data.upvotes;
                }
            }

            const acceptBtn = e.target.closest('.btn-accept-answer');
            if (acceptBtn) {
                const answerId = acceptBtn.getAttribute('data-answer-id');
                const res = await fetch('/Community/AcceptAnswer', {
                    method: 'POST',
                    headers: {
                        'Content-Type': 'application/x-www-form-urlencoded',
                        'RequestVerificationToken': getAntiForgeryToken()
                    },
                    body: new URLSearchParams({ answerId }).toString()
                });
                if (res.ok) {
                    answerList.innerHTML = await res.text();
                }
            }
        });
    }

    // 5. AJAX Admin Quick Moderation
    document.querySelectorAll('.btn-moderate-question').forEach(btn => {
        btn.addEventListener('click', async () => {
            const id = btn.getAttribute('data-id');
            const operation = btn.getAttribute('data-op');
            if (operation === 'delete' && !confirm('Xóa vĩnh viễn câu hỏi này?')) return;

            const res = await fetch('/Admin/ModerateQuestion', {
                method: 'POST',
                headers: {
                    'Content-Type': 'application/x-www-form-urlencoded',
                    'RequestVerificationToken': getAntiForgeryToken()
                },
                body: new URLSearchParams({ id, operation }).toString()
            });
            if (res.ok) {
                location.reload();
            }
        });
    });

    document.querySelectorAll('.btn-moderate-answer').forEach(btn => {
        btn.addEventListener('click', async () => {
            const id = btn.getAttribute('data-id');
            const res = await fetch('/Admin/ModerateAnswer', {
                method: 'POST',
                headers: {
                    'Content-Type': 'application/x-www-form-urlencoded',
                    'RequestVerificationToken': getAntiForgeryToken()
                },
                body: new URLSearchParams({ id }).toString()
            });
            if (res.ok) location.reload();
        });
    });

    document.querySelectorAll('.btn-moderate-review').forEach(btn => {
        btn.addEventListener('click', async () => {
            const id = btn.getAttribute('data-id');
            const res = await fetch('/Admin/ModerateReview', {
                method: 'POST',
                headers: {
                    'Content-Type': 'application/x-www-form-urlencoded',
                    'RequestVerificationToken': getAntiForgeryToken()
                },
                body: new URLSearchParams({ id }).toString()
            });
            if (res.ok) location.reload();
        });
    });
});
