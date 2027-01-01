{{/*
  One plain name for every object. It is not built from the release name, because
  the Deployment's selector uses it and a selector is immutable.
*/}}
{{- define "foxpro.name" -}}
{{- default "foxpro-demo" .Values.fullnameOverride -}}
{{- end -}}

{{- define "foxpro.labels" -}}
app.kubernetes.io/name: {{ include "foxpro.name" . }}
app.kubernetes.io/instance: {{ .Release.Name }}
app.kubernetes.io/managed-by: {{ .Release.Service }}
app.kubernetes.io/version: {{ .Chart.AppVersion | quote }}
helm.sh/chart: {{ .Chart.Name }}-{{ .Chart.Version }}
{{- end -}}

{{- define "foxpro.selectorLabels" -}}
app: {{ include "foxpro.name" . }}
{{- end -}}

{{/*
  By digest when there is one, by tag otherwise, and never by an assumed tag.
*/}}
{{- define "foxpro.image" -}}
{{- $repository := required "image.repository is required, for example registry.example.com/foxpro-migration" .Values.image.repository -}}
{{- if .Values.image.digest -}}
{{ $repository }}@{{ .Values.image.digest }}
{{- else -}}
{{ $repository }}:{{ required "image.digest or image.tag is required" .Values.image.tag }}
{{- end -}}
{{- end -}}
