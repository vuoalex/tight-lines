<script setup lang="ts">
import { ref } from "vue";
import { ApiError } from "@/api/client";
import { getReports, resolveReports, type ReportDetails, type ReportGroup } from "@/api/admin";
import { reasonLabels } from "@/api/moderation";
import { usePageSignal } from "@/composables/usePageSignal";
import { useAuthStore } from "@/stores/auth";
import AdminContent from "./AdminContent.vue";
import type { ModerationAction } from "./ModerationDialog.vue";
import RelativeTime from "./RelativeTime.vue";

const props = defineProps<{ group: ReportGroup }>();
const emit = defineEmits<{
  decide: [action: ModerationAction];
  reload: [];
  stale: [status: number];
}>();
const auth = useAuthStore();
const signal = usePageSignal();
const item = props.group.kind === "posts" ? "post" : "comment";
const details = ref<ReportDetails | null>(null);
const loading = ref(false);
const failed = ref(false);

async function toggle() {
  if (loading.value) return;
  if (details.value) {
    details.value = null;
    return;
  }
  loading.value = true;
  failed.value = false;
  try {
    details.value = await getReports(props.group, signal);
  } catch (error) {
    if (signal.aborted) return;
    if (error instanceof ApiError && (error.status === 404 || error.status === 409)) {
      emit("stale", error.status);
    } else failed.value = true;
  } finally {
    loading.value = false;
  }
}

function decide(action: "dismiss" | "remove" | "ban") {
  if (!details.value) return;
  const target = details.value.target;
  const author = "@" + target.author.handle;
  const subject = `${item} #${target.id} by ${author}`;
  const submit = resolveReports(target, action);
  if (action === "dismiss") {
    emit("decide", {
      title: `Dismiss reports on ${subject}?`,
      description:
        "This closes all open reports and lifts any automatic hold. Dismissal is final. You can’t reopen these reports.",
      label: "Dismiss reports",
      submit,
    });
  } else if (action === "remove") {
    emit("decide", {
      title: `Remove ${subject}?`,
      description: `This hides the ${item} from everyone and closes all its open reports. Only moderators see this reason and note.`,
      label: `Remove ${item}`,
      danger: true,
      reasons: "content",
      submit,
    });
  } else {
    emit("decide", {
      title: `Ban ${author}?`,
      description:
        "This blocks login and hides their profile, posts, comments and likes. Reports stay open for a separate decision. Only moderators see this reason and note.",
      label: "Ban author",
      danger: true,
      reasons: "content",
      submit,
    });
  }
}
</script>

<template>
  <h3 tabindex="-1">
    {{ item === "post" ? "Post" : "Comment" }} #{{ group.id }} by @{{ group.handle }}
  </h3>
  <p>
    <strong>{{ group.openCount }} open {{ group.openCount === 1 ? "report" : "reports" }}</strong>
    · First reported <RelativeTime :datetime="group.oldest" />
  </p>
  <p v-if="group.isBanned"><strong>Author banned</strong></p>
  <p v-if="group.moderationStatus === 'AutoHidden'">Automatically hidden pending review</p>
  <p v-else>Content status · {{ group.moderationStatus }}</p>
  <p v-if="failed" class="alert" role="alert">Could not load reports.</p>
  <button
    class="button button--ghost"
    :aria-expanded="!!details"
    :aria-disabled="loading"
    @click="toggle"
  >
    {{ loading ? "Loading…" : failed ? "Try again" : details ? "Hide details" : "Review reports" }}
  </button>
  <div v-if="details" class="details">
    <AdminContent :target="details.target" @reload="$emit('reload')">
      <template #reports>
        <h4>Open reports</h4>
        <ul>
          <li v-for="(report, i) in details.items" :key="i">
            <strong>{{ reasonLabels[report.reason] }}</strong> ·
            <time :datetime="report.createdAt">{{
              new Date(report.createdAt).toLocaleString()
            }}</time>
            <p v-if="report.note">{{ report.note }}</p>
          </li>
        </ul>
      </template>
      <div class="social-actions">
        <button class="button" @click="decide('dismiss')">Dismiss reports</button>
        <button class="button button--ghost button--danger" @click="decide('remove')">
          Remove {{ item }}
        </button>
        <button
          v-if="!details.target.isBanned && auth.user?.id !== details.target.author.id"
          class="button button--ghost button--danger"
          @click="decide('ban')"
        >
          Ban author
        </button>
      </div>
    </AdminContent>
  </div>
</template>

<style scoped>
.details {
  border-top: 1px solid var(--color-divider);
  margin-top: 1rem;
  padding-top: 1rem;
}
h4 {
  margin-bottom: 0.5rem;
}
ul {
  list-style: none;
  padding: 0;
  margin-top: 0;
}
li {
  border-block-start: 1px solid var(--color-divider);
  padding-block: 0.75rem;
}
li p {
  white-space: pre-wrap;
  margin: 0.25rem 0 0;
}
</style>
