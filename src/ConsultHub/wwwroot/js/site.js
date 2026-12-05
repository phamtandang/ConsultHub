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

    // 3. AJAX Consultation 1-1 Chat Send & Refresh
    const chatForm = document.getElementById('consultation-message-form');
    const chatContainer = document.getElementById('consultation-messages-container');
    const chatRefreshBtn = document.getElementById('refresh-messages-btn');

    if (chatForm && chatContainer) {
        chatForm.addEventListener('submit', async (e) => {
            e.preventDefault();
            const contentInput = document.getElementById('chat-message-content');
            const sessionId = chatForm.querySelector('input[name="sessionId"]').value;
            const content = contentInput.value.trim();
            if (!content) return;

            const body = new URLSearchParams({ sessionId, content });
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
                contentInput.value = '';
                chatContainer.scrollTop = chatContainer.scrollHeight;
            } else {
                const err = await res.text();
                alert(err || 'Không thể gửi tin nhắn.');
            }
        });
    }

    if (chatRefreshBtn && chatContainer) {
        chatRefreshBtn.addEventListener('click', async () => {
            const sessionId = chatRefreshBtn.getAttribute('data-session-id');
            const res = await fetch(`/Consultations/Messages/${sessionId}`);
            if (res.ok) {
                chatContainer.innerHTML = await res.text();
                chatContainer.scrollTop = chatContainer.scrollHeight;
            }
        });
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
