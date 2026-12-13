using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace LineConsole.Infrastructure.Data.EfEntities.Media;

/// <summary>沒有設定 S3 時（展示模式、本機），上傳的圖片檔案存在這裡</summary>
[Table("media_blobs")]
public class MediaBlobEntity
{
    [Key, Column("id")] public Guid Id { get; set; }

    [Required, MaxLength(30), Column("content_type")]
    public string ContentType { get; set; } = "image/jpeg";

    [Required, Column("data")]
    public byte[] Data { get; set; } = [];

    [Column("created_at")] public DateTime CreatedAt { get; set; }
}
